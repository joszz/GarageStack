using GarageStack.Core.Helpers;
using GarageStack.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace GarageStack.Data.Extensions;

/// <summary>Reads the outside temperature past the 0 a parked car may send without measuring (<see cref="OutsideTemperature"/>).</summary>
public static class OutsideTemperatureExtensions
{
    /// <summary>
    /// The newest outside temperature the car measured since <paramref name="since"/>, in degrees
    /// Celsius, or null without one. A 0 it did not measure is passed over for the reading before it.
    /// </summary>
    public static async Task<double?> GetOutsideTemperatureAsync(
        this IQueryable<TelemetrySnapshot> snapshots, int vehicleId, DateTime since, CancellationToken ct)
    {
        var newest = await NewestAsync(snapshots.Where(s => s.RecordedAt >= since), vehicleId, ct);
        if (newest is null || !OutsideTemperature.IsParkedZero(newest.Celsius, newest.EngineRunning))
            return newest?.Celsius;

        var before = await NewestAsync(snapshots.Where(OutsideTemperature.StandsByItself), vehicleId, ct);
        if (OutsideTemperature.IsMeasuredZero(before?.Celsius)) return newest.Celsius;
        return before?.RecordedAt >= since ? before.Celsius : null;
    }

    /// <summary>Whether the car measured the 0 that is its newest outside temperature.</summary>
    public static async Task<bool> IsOutsideZeroMeasuredAsync(
        this IQueryable<TelemetrySnapshot> snapshots, int vehicleId, CancellationToken ct) =>
        await snapshots.GetOutsideTemperatureAsync(vehicleId, DateTime.UnixEpoch, ct) == 0;

    private sealed record Reading(double? Celsius, bool? EngineRunning, DateTime RecordedAt);

    private static Task<Reading?> NewestAsync(IQueryable<TelemetrySnapshot> snapshots, int vehicleId, CancellationToken ct) =>
        snapshots.AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.ExteriorTemperature != null)
            .OrderByDescending(s => s.RecordedAt)
            .Select(s => new Reading(s.ExteriorTemperature, s.EngineRunning, s.RecordedAt))
            .FirstOrDefaultAsync(ct);
}
