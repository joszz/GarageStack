using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data;
using Microsoft.EntityFrameworkCore;

namespace GarageStack.Worker.Services;

/// <summary>
/// Whether a run should go ahead: <paramref name="SkipReason"/> is why not, or null when it should.
/// <paramref name="ForecastC"/> is the forecast's temperature when that stood in for a reading.
/// </summary>
public readonly record struct ClimateScheduleCheck(ClimateScheduleOutcome? SkipReason, double? ForecastC);

/// <summary>
/// Checks a climate schedule's run against where the car is, whether it is being driven and how
/// cold it is outside: when it is due (<see cref="ClimateScheduleRunner"/>), and shortly before, to
/// say it is coming (<see cref="ClimateScheduleAnnouncer"/>).
/// </summary>
public sealed class ClimateScheduleConditionReader(IServiceScopeFactory scopeFactory, IWeatherClient weather, TimeProvider time)
{
    /// <summary>
    /// How old an outside temperature may be and still decide a run. A parked car is polled
    /// rarely, and yesterday afternoon's reading says nothing about this morning. Without one, the
    /// forecast for the parked spot decides, when WEATHER_ENABLED.
    /// </summary>
    internal static readonly TimeSpan ExteriorReadingMaxAge = TimeSpan.FromHours(3);

    /// <summary>Checks the run of <paramref name="schedule"/> at <paramref name="runUtc"/>, by what is known now.</summary>
    public async Task<ClimateScheduleCheck> CheckAsync(ClimateSchedule schedule, DateTime runUtc, CancellationToken ct)
    {
        if (ClimateScheduleConditions.IsAway(schedule, schedule.Vehicle.ParkedLatitude, schedule.Vehicle.ParkedLongitude))
            return new(ClimateScheduleOutcome.SkippedAway, null);

        using var scope = scopeFactory.CreateScope();
        var telemetry = scope.ServiceProvider.GetRequiredService<ITelemetryRepository>();
        var latest = await telemetry.GetMergedLatestAsync(schedule.VehicleId, ct);

        // Not the merged snapshot's value, which can be any age: only a recent reading counts.
        var since = time.GetUtcNow().UtcDateTime - ExteriorReadingMaxAge;
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var readingC = await db.TelemetrySnapshots.AsNoTracking()
            .Where(s => s.VehicleId == schedule.VehicleId && s.RecordedAt >= since && s.ExteriorTemperature != null)
            .OrderByDescending(s => s.RecordedAt)
            .Select(s => s.ExteriorTemperature)
            .FirstOrDefaultAsync(ct);

        var forecastC = readingC is null ? await ForecastTemperatureAsync(db, schedule.VehicleId, latest, runUtc, ct) : null;
        return new(ClimateScheduleConditions.SkipReason(schedule, latest?.EngineRunning, readingC ?? forecastC), forecastC);
    }

    // The forecast's temperature for the hour of the run where the car stands: where it was parked,
    // or its last known position. Null without a forecast, which leaves the run to go ahead.
    private async Task<double?> ForecastTemperatureAsync(
        AppDbContext db, int vehicleId, TelemetrySnapshot? latest, DateTime runUtc, CancellationToken ct)
    {
        if (!weather.Enabled) return null;

        var vehicle = await db.Vehicles.AsNoTracking()
            .Where(v => v.Id == vehicleId)
            .Select(v => new { v.ParkedLatitude, v.ParkedLongitude })
            .FirstOrDefaultAsync(ct);
        var (lat, lon) = vehicle is { ParkedLatitude: { } plat, ParkedLongitude: { } plon }
            ? (plat, plon)
            : (latest?.Latitude, latest?.Longitude);
        if (lat is not { } latitude || lon is not { } longitude) return null;

        var forecast = await weather.GetForecastAsync(latitude, longitude, ct);
        return forecast?.HourAt(runUtc)?.TemperatureC;
    }
}
