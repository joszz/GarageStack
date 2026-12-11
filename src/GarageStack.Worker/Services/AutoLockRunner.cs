using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.Extensions.Localization;

namespace GarageStack.Worker.Services;

/// <summary>
/// Locks a car that <see cref="AutoLockService"/> found left unlocked and has just claimed the lock
/// for: sends the lock, records how it went and tells the user. A lock that did not go through ends
/// as the "left unlocked" alert, whose button tries again.
/// </summary>
public sealed class AutoLockRunner(
    IServiceScopeFactory scopeFactory,
    IVehicleCommandClient commands,
    IPushSender pushSender,
    IStringLocalizer<NotificationStrings> strings,
    TimeProvider time,
    ILoggerFactory loggers)
{
    internal const string LockCommand = "lock";
    internal const string LockValue = "True";

    /// <summary>The log category every command writes a line to, as the Api's commands do.</summary>
    internal const string CommandLogCategory = "GarageStack.Commands";

    private readonly ILogger _logger = loggers.CreateLogger<AutoLockRunner>();
    private readonly ILogger _commandLog = loggers.CreateLogger(CommandLogCategory);

    /// <summary>The wait before a busy car gets the lock again.</summary>
    internal TimeSpan BusyRetryDelay { get; init; } = BusyCarRetry.DefaultDelay;

    /// <summary>Locks <paramref name="vehicle"/>, found left unlocked by <paramref name="trigger"/>.</summary>
    public async Task<AutoLockOutcome> RunAsync(Vehicle vehicle, AutoLockTrigger trigger, CancellationToken ct)
    {
        // Sent by nobody in particular, so the line names what sent it instead.
        _commandLog.LogInformation("Command {Command}={Value} sent for VIN={Vin} by walk-away locking ({Trigger})",
            LockCommand, LockValue, LogRedaction.Vin(vehicle.Vin), trigger);

        var answer = await SendAsync(vehicle, ct);
        var outcome = answer switch
        {
            { Answered: true, Success: true } => AutoLockOutcome.Locked,
            { Answered: true } => AutoLockOutcome.Failed,
            _ => AutoLockOutcome.NoAnswer,
        };
        _logger.LogInformation("Walk-away locking of vehicleId={VehicleId}: {Outcome}", vehicle.Id, outcome);

        await RecordAsync(vehicle.Id, outcome, answer.Detail, ct);
        var (category, title, body) = BuildNotification(outcome, strings);
        await pushSender.SendToAllAsync(title, body, ct, category, vehicle.Id);
        return outcome;
    }

    private Task<CommandAnswer> SendAsync(Vehicle vehicle, CancellationToken ct)
    {
        // Until the car's account is known, no command can be addressed to it.
        if (vehicle.SaicUser is null) return Task.FromResult(new CommandAnswer(true, false, null));

        return commands.SendWhenFreeAsync(vehicle.Vin, LockCommand, LockValue, BusyRetryDelay, time,
            retry => _logger.LogInformation(
                "Walk-away locking of vehicleId={VehicleId}: the car was busy, sending the lock again in {Seconds}s ({Retry}/{Retries})",
                vehicle.Id, BusyRetryDelay.TotalSeconds, retry, BusyCarRetry.Retries),
            ct);
    }

    private async Task RecordAsync(int vehicleId, AutoLockOutcome outcome, string? detail, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var rules = scope.ServiceProvider.GetRequiredService<IAutoLockRuleRepository>();
        await rules.SaveAsync(vehicleId, r =>
        {
            r.LastOutcome = outcome;
            r.LastDetail = outcome == AutoLockOutcome.Failed ? detail.Truncate(AutoLockLimits.DetailMaxLength) : null;
        }, ct);
    }

    /// <summary>
    /// The push for a lock: that it locked, or else the "left unlocked" alert, whose Lock button
    /// tries again.
    /// </summary>
    internal static (string Category, string Title, string Body) BuildNotification(
        AutoLockOutcome outcome, IStringLocalizer<NotificationStrings> strings) =>
        outcome == AutoLockOutcome.Locked
            ? (NotificationCategories.AutoLocked, strings["AutoLockedTitle"].Value, strings["AutoLockedBody"].Value)
            : (NotificationCategories.UnlockedParked, strings["UnlockedParkedTitle"].Value, strings["AutoLockFailedBody"].Value);
}
