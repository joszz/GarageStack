using System.Collections.Concurrent;
using System.Threading.Channels;
using GarageStack.Api.Health;
using GarageStack.Api.Hubs;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data.Extensions;
using Microsoft.AspNetCore.SignalR;
using Npgsql;

namespace GarageStack.Api.Services;

internal sealed class TelemetryNotificationService(
    IConfiguration config,
    IHubContext<TelemetryHub> hubContext,
    VehicleFollowers followers,
    IServiceScopeFactory scopeFactory,
    VehicleCommandGate commandGate,
    VehicleCommandRequestHandler commandRequests,
    WorkerHeartbeatMonitor workerHeartbeats,
    GatewaySignInMonitor gatewaySignIn,
    PhoneFusionMonitor phoneFusion,
    ClimateRunBroadcaster climateRuns,
    TimeProvider clock,
    ILogger<TelemetryNotificationService> logger) : BackgroundService
{
    // Trailing-edge debounce per vehicle: coalesces rapid MQTT bursts (multiple
    // topics per poll cycle) into a single SignalR broadcast after a quiet period.
    private readonly ConcurrentDictionary<int, CancellationTokenSource> _pending = new();
    internal static readonly TimeSpan QuietPeriod = TimeSpan.FromSeconds(2);

    // Listening sends nothing, so a connection cut without a goodbye (a restarted router, a proxy
    // that drops what is idle) would look alive for good. Asking the server now and then finds out.
    private const int KeepAliveSeconds = 30;

    private bool _reportedUnreadableHeartbeat;

    private record PgEvent(string Channel, string Payload);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var connectionString = config.GetConnectionString("DefaultConnection");
        if (string.IsNullOrEmpty(connectionString))
        {
            logger.LogWarning("No DefaultConnection configured -- real-time SignalR updates disabled");
            return;
        }

        var channel = Channel.CreateUnbounded<PgEvent>(new UnboundedChannelOptions { SingleReader = true });

        _ = ListenAsync(connectionString, channel.Writer, stoppingToken);

        await foreach (var evt in channel.Reader.ReadAllAsync(stoppingToken))
            Handle(evt.Channel, evt.Payload, stoppingToken);
    }

    internal void Handle(string channel, string payload, CancellationToken stoppingToken)
    {
        switch (channel)
        {
            case PgChannels.TelemetryUpdated:
                if (int.TryParse(payload, out var vehicleId))
                    ScheduleBroadcast(vehicleId, stoppingToken);
                break;
            case PgChannels.NotificationCreated:
                _ = BroadcastNotificationAsync(payload, stoppingToken);
                break;
            case PgChannels.TripCompleted:
                if (int.TryParse(payload, out var tripVehicleId))
                    _ = BroadcastTripCompletedAsync(tripVehicleId, stoppingToken);
                break;
            case PgChannels.CommandResult:
                _ = HandleCommandResultAsync(payload, stoppingToken);
                break;
            case PgChannels.ClimateRunChanged:
                if (int.TryParse(payload, out var runVehicleId))
                    _ = climateRuns.ChangedAsync(runVehicleId, stoppingToken);
                break;
            case PgChannels.VehicleCommandRequested:
                // Detached like the rest: a request can wait up to its deadline for the
                // command gate, and the command_result that frees the gate has to get past it.
                _ = commandRequests.HandleAsync(payload, stoppingToken);
                break;
            case PgChannels.WorkerHeartbeat:
                if (WorkerHeartbeatPayload.FromJson(payload) is { } heartbeat)
                {
                    workerHeartbeats.Record(heartbeat);
                    phoneFusion.Record(heartbeat.PhoneFusionPaused);
                    _ = gatewaySignIn.UpdateAsync(heartbeat.GatewaySignedIn, stoppingToken);
                }
                else if (!_reportedUnreadableHeartbeat)
                {
                    // A Worker from another release speaks a format this API does not read,
                    // and the readiness check will call the Worker missing. Said once.
                    _reportedUnreadableHeartbeat = true;
                    logger.LogWarning("Ignoring worker heartbeats this API cannot read ({PayloadBytes} bytes); is the Worker the same version?", payload.Length);
                }
                break;
        }
    }

    /// <summary>The app's own connection, kept alive unless the deployment chose how itself.</summary>
    internal static string ListenConnectionString(string connectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        if (builder.KeepAlive == 0) builder.KeepAlive = KeepAliveSeconds;
        return builder.ConnectionString;
    }

    private async Task ListenAsync(string connectionString, ChannelWriter<PgEvent> writer, CancellationToken ct)
    {
        connectionString = ListenConnectionString(connectionString);
        var listenCommand = string.Join("; ", PgChannels.All.Select(c => $"LISTEN {c}"));
        var channelList = string.Join(", ", PgChannels.All);

        var outage = new OutageLog(logger, "PostgreSQL LISTEN connection", TimeSpan.FromMinutes(5));

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var conn = new NpgsqlConnection(connectionString);
                await conn.OpenAsync(ct);

                await using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = listenCommand;
                    await cmd.ExecuteNonQueryAsync(ct);
                }

                logger.LogInformation("Listening for PostgreSQL notifications on {Channels}", channelList);
                outage.Recovered();

                conn.Notification += (_, e) => writer.TryWrite(new PgEvent(e.Channel, e.Payload));

                while (!ct.IsCancellationRequested)
                    await conn.WaitAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                outage.Failed(ex);
                try { await Task.Delay(5_000, ct); }
                catch (OperationCanceledException) { break; }
            }
        }
    }

    private void ScheduleBroadcast(int vehicleId, CancellationToken stoppingToken)
    {
        if (_pending.TryRemove(vehicleId, out var old))
        {
            old.Cancel();
            old.Dispose();
        }

        var cts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        _pending[vehicleId] = cts;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(QuietPeriod, clock, cts.Token);
                await BroadcastTelemetryAsync(vehicleId, stoppingToken);
            }
            catch (OperationCanceledException) { }
            finally
            {
                _pending.TryRemove(new KeyValuePair<int, CancellationTokenSource>(vehicleId, cts));
                cts.Dispose();
            }
        }, cts.Token);
    }

    private async Task BroadcastTelemetryAsync(int vehicleId, CancellationToken ct)
    {
        // The car reports all day, mostly with no browser open. One that opens now reads the
        // state itself.
        if (!followers.Any(vehicleId)) return;

        try
        {
            using var scope = scopeFactory.CreateScope();
            var repo = scope.ServiceProvider.GetRequiredService<ITelemetryRepository>();
            var snapshot = await repo.GetCurrentStateAsync(vehicleId, ct);
            if (snapshot is null) return;

            // Shaped as /status answers it, so the page shows the same either way.
            var vehicles = await scope.ServiceProvider.GetRequiredService<IVehicleRepository>().GetAllAsync(ct);
            if (vehicles.FirstOrDefault(v => v.Id == vehicleId) is { } vehicle)
                snapshot = VehicleEquipment.WithoutMissingEquipment(snapshot, vehicle);

            await hubContext.Clients.Group(TelemetryHub.GroupFor(vehicleId))
                .SendAsync("telemetryUpdated", snapshot, ct);

            logger.LogDebug("SignalR broadcast telemetryUpdated for vehicleId={VehicleId}", vehicleId);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to broadcast telemetry for vehicleId={VehicleId}", vehicleId);
        }
    }

    private async Task BroadcastNotificationAsync(string json, CancellationToken ct)
    {
        try
        {
            var notification = NotificationCreatedPayload.FromJson(json);
            if (notification is null) return;

            await hubContext.Clients.All.SendAsync("notificationReceived", notification, ct);
            logger.LogDebug("SignalR broadcast notificationReceived id={Id}", notification.Id);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to broadcast notification");
        }
    }

    private async Task BroadcastTripCompletedAsync(int vehicleId, CancellationToken ct)
    {
        try
        {
            await hubContext.Clients.Group(TelemetryHub.GroupFor(vehicleId))
                .SendAsync("tripCompleted", vehicleId, ct);

            logger.LogDebug("SignalR broadcast tripCompleted for vehicleId={VehicleId}", vehicleId);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to broadcast tripCompleted for vehicleId={VehicleId}", vehicleId);
        }
    }

    // The gateway has answered a command: it is free for the next one, and the browser that sent
    // it can stop waiting on telemetry to find out whether it worked.
    private async Task HandleCommandResultAsync(string json, CancellationToken ct)
    {
        try
        {
            var result = CommandResultPayload.FromJson(json);
            if (result is null) return;

            commandGate.Complete(result.Vin, result.Topic);

            var message = CommandResultMessage.From(result);
            if (message is null)
            {
                logger.LogDebug("Command result for {Topic} is not a command the API sends; not broadcast", result.Topic);
                return;
            }

            await hubContext.Clients.Group(TelemetryHub.GroupFor(result.VehicleId))
                .SendAsync("commandResult", message, ct);

            logger.LogDebug("SignalR broadcast commandResult {Command} success={Success} for vehicleId={VehicleId}",
                message.Command, message.Success, result.VehicleId);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to handle command result");
        }
    }
}
