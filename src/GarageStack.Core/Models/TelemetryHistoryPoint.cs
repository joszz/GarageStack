using System.Linq.Expressions;

namespace GarageStack.Core.Models;

/// <summary>
/// The slice of a <see cref="TelemetrySnapshot"/> the statistics read. The daily statistics are
/// built from these instead of full snapshots: a long period holds thousands of rows, and every
/// field the statistics ignore would otherwise be loaded from the database for nothing. The
/// repository reads this type's field list to decide which rows are worth returning, so that
/// filter follows any change made here. The AddChartIndex migration's partial index lists the
/// same fields in raw SQL; ChartIndexTests fails when the two drift apart. A field in
/// <see cref="ReadAlongOnly"/> is read from the rows the others select but selects none itself.
/// </summary>
public sealed record TelemetryHistoryPoint(
    DateTime RecordedAt,
    double? FuelLevelPercent,
    double? EvSocPercent,
    double? PowerUsageOfDay,
    double? BatteryVoltage,
    bool? ClimateOn,
    bool? IsCharging,
    double? TyrePressureFrontLeft,
    double? TyrePressureFrontRight,
    double? TyrePressureRearLeft,
    double? TyrePressureRearRight,
    double? MileageOfTheDay,
    double? MileageSinceLastCharge,
    double? HvSocKwh,
    double? HvTotalCapacityKwh,
    double? PowerUsageSinceLastCharge,
    double? ExteriorTemperature,
    double? OdometerKm,
    bool? EngineRunning = null,
    DateTime? LastChargeStateAt = null,
    double? InteriorTemperature = null)
{
    /// <summary>
    /// Fields read from the rows the other fields select, without selecting a row themselves, so
    /// they need not be in the filter or the partial index. The temperatures and the
    /// odometer come in the car's status poll with the 12 V battery's voltage and the tyre
    /// pressures, which the Worker folds into one row, so every reading of them lands in a row the
    /// statistics read anyway. Whether the engine runs comes in that row too (every row with a 12 V
    /// reading carried it, checked on a production database), and tells a parked reading of the
    /// 12 V battery from one the DC-DC converter holds up while driving. The charge poll's stamp comes
    /// with the state of charge, and tells a poll sent again from a new one. Adding them to the filter
    /// would only change the index on the largest table for nothing.
    /// </summary>
    public static readonly IReadOnlySet<string> ReadAlongOnly = new HashSet<string>
    {
        nameof(ExteriorTemperature), nameof(OdometerKm), nameof(EngineRunning), nameof(LastChargeStateAt),
        nameof(InteriorTemperature),
    };

    /// <summary>
    /// One projection shared by the EF query (as an expression tree) and the in-memory demo
    /// repository (compiled), so the field list exists exactly once.
    /// </summary>
    public static readonly Expression<Func<TelemetrySnapshot, TelemetryHistoryPoint>> Projection =
        s => new TelemetryHistoryPoint(
            s.RecordedAt,
            s.FuelLevelPercent,
            s.EvSocPercent,
            s.PowerUsageOfDay,
            s.BatteryVoltage,
            s.ClimateOn,
            s.IsCharging,
            s.TyrePressureFrontLeft,
            s.TyrePressureFrontRight,
            s.TyrePressureRearLeft,
            s.TyrePressureRearRight,
            s.MileageOfTheDay,
            s.MileageSinceLastCharge,
            s.HvSocKwh,
            s.HvTotalCapacityKwh,
            s.PowerUsageSinceLastCharge,
            s.ExteriorTemperature,
            s.OdometerKm,
            s.EngineRunning,
            s.LastChargeStateAt,
            s.InteriorTemperature);

    private static readonly Func<TelemetrySnapshot, TelemetryHistoryPoint> Compiled = Projection.Compile();

    public static TelemetryHistoryPoint FromSnapshot(TelemetrySnapshot snapshot) => Compiled(snapshot);
}
