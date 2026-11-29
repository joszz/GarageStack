using GarageStack.Core.Configuration;
using GarageStack.Core.Interfaces;

namespace GarageStack.Api.Services;

/// <summary>
/// Hands the SAIC gateway the refresh periods GarageStack's configuration sets
/// (<see cref="GatewayRefreshOptions"/>): to each car once per run of the API, retained, so the
/// gateway keeps them through its own restarts. Looks for cars that have not had them yet every
/// five minutes, so a car added later gets them too. Does nothing when no period is set.
/// </summary>
public sealed class GatewayRefreshPublisher(
    IServiceScopeFactory scopes,
    IRetainedMqttPublisher mqtt,
    GatewayRefreshOptions options,
    ILogger<GatewayRefreshPublisher> logger) : BackgroundService
{
    internal static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    // Long enough for the publisher's connection and the first reports after a restart.
    private static readonly TimeSpan FirstRunDelay = TimeSpan.FromSeconds(30);

    // The cars, under the MG account they were seen with, that have had the periods this run.
    private readonly HashSet<(string SaicUser, string Vin)> _handed = [];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.Settings.Count == 0)
            return;
        LogSettings();

        try
        {
            await Task.Delay(FirstRunDelay, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await PublishToNewCarsAsync(stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    // A broker that is down only delays the periods; it must never stop the API.
                    logger.LogWarning(ex, "Handing the gateway its refresh periods failed; trying again in {Minutes} minutes", Interval.TotalMinutes);
                }

                await Task.Delay(Interval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    /// <summary>Sends the periods to every car that has not had them this run.</summary>
    /// <returns>How many cars got them.</returns>
    internal async Task<int> PublishToNewCarsAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var vehicles = scope.ServiceProvider.GetRequiredService<IVehicleRepository>();

        var handed = 0;
        foreach (var vehicle in await vehicles.GetAllAsync(ct))
        {
            // The gateway's topics name the MG account, so a car it has not reported under one yet
            // has no topic to send to; it gets the periods once it has.
            if (string.IsNullOrEmpty(vehicle.SaicUser) || _handed.Contains((vehicle.SaicUser, vehicle.Vin)))
                continue;

            foreach (var (topic, payload) in options.Messages(vehicle.SaicUser, vehicle.Vin))
                await mqtt.PublishRetainedAsync(topic, payload, ct);

            _handed.Add((vehicle.SaicUser, vehicle.Vin));
            handed++;
        }

        if (handed > 0)
            logger.LogInformation("Handed the gateway its refresh periods for {Count} car(s)", handed);
        return handed;
    }

    private void LogSettings()
    {
        foreach (var setting in options.Settings)
        {
            var variable = VariableFor(setting.Period.Key);
            if (setting.Adjusted)
            {
                logger.LogWarning(
                    "{Variable} is outside {Min} to {Max} seconds; the gateway gets {Seconds} seconds instead",
                    variable, setting.Period.MinSeconds, setting.Period.MaxSeconds, setting.Seconds);
            }
            else
            {
                logger.LogInformation("{Variable}: the gateway gets {Seconds} seconds", variable, setting.Seconds);
            }
        }
    }

    // The variable an operator sets, for a log line they can act on; the key when none fills it.
    private static string VariableFor(string key) =>
        EnvironmentAliases.Map.FirstOrDefault(alias => alias.Value == key).Key ?? key;
}
