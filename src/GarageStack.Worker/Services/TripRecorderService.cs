using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Extensions;
using Microsoft.Extensions.Localization;

namespace GarageStack.Worker.Services;

/// <summary>
/// Runs <see cref="TripRecorder"/> for every vehicle on a timer. A trip counts as finished five
/// minutes after the car parks, or <see cref="TripSegmenter.GapThreshold"/> after the last fix, so
/// checking every few minutes saves it soon after that without asking the database anything in between.
/// </summary>
public class TripRecorderService(
    ILogger<TripRecorderService> logger,
    IServiceScopeFactory scopeFactory,
    TimeProvider? clock = null) : PeriodicBackgroundService(logger)
{
    private DateTime UtcNow => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    protected override string Name => "Trip recorder";

    // No initial delay, so a fresh install saves its history right away.
    protected override TimeSpan Interval => TimeSpan.FromMinutes(5);

    protected override async Task RunOnceAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var vehicles = await scope.ServiceProvider.GetRequiredService<IVehicleRepository>().GetAllAsync(ct);
        await Isolated.ForEachAsync(vehicles, vehicle => RecordAsync(vehicle, ct), ct);
    }

    // In a scope of its own, so what a failed save leaves behind is not saved with the next car.
    private async Task RecordAsync(Vehicle vehicle, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var trips = services.GetRequiredService<ITripRepository>();
        var recorder = new TripRecorder(services.GetRequiredService<ITelemetryRepository>(), trips, logger);

        // Where recording stood: what this run saves ends after it. None yet is a fresh install,
        // whose first run saves the whole history, which is no news to tell.
        var recordedUntil = await trips.GetRecordedUntilAsync(vehicle.Id, ct);
        var saved = await recorder.RecordAsync(vehicle.Id, UtcNow, ct);
        if (saved == 0) return;

        logger.LogInformation("Saved {Count} finished trip(s) for VIN={Vin}", saved, LogRedaction.Vin(vehicle.Vin));
        // A saved trip can differ from the live one the page shows (a start moved to the parking
        // spot), or be new to it: a drive no poll caught is only found here.
        await services.GetRequiredService<AppDbContext>().Database
            .NotifyAsync(PgChannels.TripCompleted, vehicle.Id.ToString(), ct);

        if (recordedUntil is { } line)
        {
            var routeAlerts = new FavouriteRouteAlerts(
                logger,
                services.GetRequiredService<IPushSender>(),
                services.GetRequiredService<IStringLocalizer<NotificationStrings>>());
            await TellFavouriteRoutesAsync(services, routeAlerts, trips, vehicle.Id, line, ct);
        }
    }

    // The trips this run saved, told for the favourite routes they run. A trip's start can be moved
    // back to where the car was parked, before the line, so they are picked by where they ended. A
    // failure is logged rather than thrown: the trips are saved.
    private async Task TellFavouriteRoutesAsync(
        IServiceProvider services, FavouriteRouteAlerts alerts, ITripRepository trips, int vehicleId, DateTime line,
        CancellationToken ct)
    {
        try
        {
            var now = UtcNow;
            var saved = (await trips.GetLogAsync(vehicleId, line - TimeSpan.FromDays(1), now, ct))
                .Where(trip => trip.EndedAt > line)
                .ToList();
            await alerts.TripsSavedAsync(
                vehicleId, saved, now, services.GetRequiredService<IFavouriteRouteRepository>(), trips, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not tell the favourite routes of vehicleId={VehicleId}", vehicleId);
        }
    }
}
