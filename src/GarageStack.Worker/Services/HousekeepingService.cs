using GarageStack.Core.Configuration;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Worker.Services;

/// <summary>
/// Keeps the database from growing without end. Compacts each vehicle's old telemetry with
/// <see cref="TelemetryCompactor"/>, and removes cached place names and snapped trips that have
/// expired, notifications the user deleted a while ago, live trip links that ended
/// (<see cref="LiveTripLink.KeptFor"/>), and phone positions from the app once
/// <see cref="PhonePosition.KeptFor"/> has passed. Also works out the speed figures and the
/// counter use of trips saved before those were stored with the trip. Cached map POIs stay: the map shows an
/// expired tile's stations while it fetches the tile again.
/// </summary>
public class HousekeepingService(
    ILogger<HousekeepingService> logger,
    IServiceScopeFactory scopeFactory,
    TelemetryRetentionOptions retention,
    TimeProvider? clock = null) : PeriodicBackgroundService(logger)
{
    private DateTime UtcNow => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    // Nothing reads an expired answer, but a lookup may be refreshing it at this very moment.
    // A day's grace keeps out of its way.
    internal static readonly TimeSpan ExpiredCacheGrace = TimeSpan.FromDays(1);

    // The notification cooldowns read the history, deleted rows included, at most a week back.
    internal static readonly TimeSpan DeletedNotificationsKept = TimeSpan.FromDays(30);

    // Trips per save while filling in speed figures: each one reads its fixes.
    internal const int SpeedFigureBatch = 200;

    // Trips per save while filling in counter use: each one reads its counter readings.
    internal const int CounterUseBatch = 200;

    protected override string Name => "Housekeeping";

    // After the trip recorder's first run, whose line compaction waits for.
    protected override TimeSpan InitialDelay => TimeSpan.FromMinutes(10);

    protected override TimeSpan Interval => TimeSpan.FromHours(6);

    // Each step in a scope of its own: the clean-up, which keeps the promise to delete phone
    // positions after a month, does not wait on a car whose telemetry cannot be compacted.
    protected override Task RunOnceAsync(CancellationToken ct)
    {
        var now = UtcNow;
        return Isolated.RunAllAsync(ct,
            () => InScopeAsync(services => CompactAsync(services, now, ct)),
            () => InScopeAsync(services => FillTripFiguresAsync(services.GetRequiredService<ITripRepository>(), ct)),
            () => InScopeAsync(services => RemoveExpiredAsync(services, now, ct)));
    }

    private async Task InScopeAsync(Func<IServiceProvider, Task> step)
    {
        using var scope = scopeFactory.CreateScope();
        await step(scope.ServiceProvider);
    }

    private async Task CompactAsync(IServiceProvider services, DateTime now, CancellationToken ct)
    {
        var vehicles = await services.GetRequiredService<IVehicleRepository>().GetAllAsync(ct);
        await Isolated.ForEachAsync(vehicles, vehicle => InScopeAsync(async own =>
        {
            var compactor = new TelemetryCompactor(own.GetRequiredService<IHousekeepingRepository>(), retention);
            var folded = await compactor.CompactAsync(vehicle, now, ct);
            if (folded > 0)
                logger.LogInformation("Compacted old telemetry for VIN={Vin}: {Count} row(s) folded into quarter-hour rows",
                    LogRedaction.Vin(vehicle.Vin), folded);
        }), ct);
    }

    private async Task FillTripFiguresAsync(ITripRepository trips, CancellationToken ct)
    {
        var filled = await FillAsync(trips.FillSpeedFiguresAsync, SpeedFigureBatch, ct);
        if (filled > 0)
            logger.LogInformation("Worked out speed figures for {Count} trip(s) saved before they were stored", filled);

        filled = await FillAsync(trips.FillCounterUseAsync, CounterUseBatch, ct);
        if (filled > 0)
            logger.LogInformation("Worked out the counter use of {Count} trip(s) saved before it was stored", filled);
    }

    private static async Task<int> FillAsync(Func<int, CancellationToken, Task<int>> fill, int batchSize, CancellationToken ct)
    {
        int filled, total = 0;
        do
        {
            filled = await fill(batchSize, ct);
            total += filled;
        }
        while (filled == batchSize);
        return total;
    }

    private async Task RemoveExpiredAsync(IServiceProvider services, DateTime now, CancellationToken ct)
    {
        var housekeeping = services.GetRequiredService<IHousekeepingRepository>();
        int expired = 0, deleted = 0, links = 0, positions = 0;
        try
        {
            await Isolated.RunAllAsync(ct,
                async () => positions = await services.GetRequiredService<IPhonePositionRepository>()
                    .RemoveOlderThanAsync(now - PhonePosition.KeptFor, ct),
                async () => expired = await housekeeping.RemoveExpiredCacheEntriesAsync(now - ExpiredCacheGrace, ct),
                async () => deleted = await housekeeping.RemoveDeletedNotificationsAsync(now - DeletedNotificationsKept, ct),
                async () => links = await housekeeping.RemoveExpiredLiveTripLinksAsync(now - LiveTripLink.KeptFor, ct));
        }
        finally
        {
            if (expired > 0 || deleted > 0 || links > 0 || positions > 0)
                logger.LogInformation(
                    "Housekeeping removed {Expired} expired cache entries, {Deleted} deleted notifications, {Links} ended live trip links and {Positions} old phone positions",
                    expired, deleted, links, positions);
        }
    }
}
