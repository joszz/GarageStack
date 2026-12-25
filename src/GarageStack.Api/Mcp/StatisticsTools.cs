using System.ComponentModel;
using GarageStack.Api.Endpoints;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using ModelContextProtocol.Server;

namespace GarageStack.Api.Mcp;

/// <summary>Figures over days: per day, a period added up, and the tyres' trend.</summary>
[McpServerToolType]
internal sealed class StatisticsTools(McpContext context, ITelemetryRepository telemetry, ITripRepository trips)
{
    /// <summary>The most days the daily rows cover: three months is what a small model can still read.</summary>
    internal const int MaxDailyDays = 92;

    [McpServerTool(Name = "get_period_summary", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Totals for a period, already added up: trips, distance, energy (kWh, a BEV) or fuel (litres, a plain hybrid), consumption per 100 km, charges and kWh charged, and how often climate was on. Use this for questions like 'how far did I drive in November'. Default the last 30 days, at most ten years.")]
    public async Task<McpPeriodSummary> GetPeriodSummary(
        [Description("The car's VIN; leave out when there is one car.")] string? vin = null,
        [Description("First day, yyyy-MM-dd, included.")] string? from = null,
        [Description("Last day, yyyy-MM-dd, included; default today.")] string? to = null,
        [Description("IANA time zone the days are in, such as Europe/Amsterdam; default the server's.")] string? timeZone = null,
        CancellationToken ct = default)
    {
        var vehicle = await context.VehicleAsync(vin, ct);
        var vehicleType = context.VehicleType(vehicle);
        var period = context.Period(from, to, timeZone, VehicleEndpoints.DefaultStatisticsDays, VehicleEndpoints.LongestStatisticsDays);
        var (start, end) = period.Utc;
        var energyScale = await context.EnergyScaleAsync(vehicle, telemetry, ct);

        var figures = DrivingSummary.Build(
            await trips.GetSummariesAsync(vehicle.Id, start, end, ct),
            await telemetry.GetDailyStatsAsync(vehicle.Id, period.First, period.Last, period.Zone, period.Today, ct),
            vehicleType, energyScale);
        var charges = ChargeSessionHistory.Applies(vehicleType)
            ? await telemetry.GetChargeSessionsAsync(vehicle.Id, start, end, ct)
            : null;
        var climate = await telemetry.GetAggregateStatsAsync(vehicle.Id, start, end, ct);

        return new McpPeriodSummary(
            period.First, period.Last, period.Days, vehicleType,
            figures.Trips,
            Math.Round(figures.DistanceKm, 1),
            McpTime.Round(figures.EnergyKwh, 1),
            McpTime.Round(figures.FuelLitres, 1),
            McpTime.Round(figures.PerHundredKm, 1),
            figures.PerHundredKm is null ? null : DrivingSummary.CountsFuel(vehicleType) ? "L/100km" : "kWh/100km",
            figures.Partial ? true : null,
            charges?.Count,
            charges is null ? null : McpTime.Round(charges.Sum(c => c.BatteryEnergyGainedKwh ?? 0) * energyScale, 1),
            climate.ClimateUsagePct);
    }

    [McpServerTool(Name = "get_daily_stats", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("One row per local day: distance, energy or fuel used and per 100 km, average charge or fuel level, the 12 V battery's lowest voltage while parked, and the outside temperature. Default the last 30 days, at most 92.")]
    public async Task<McpDailyStats> GetDailyStats(
        [Description("The car's VIN; leave out when there is one car.")] string? vin = null,
        [Description("First day, yyyy-MM-dd, included.")] string? from = null,
        [Description("Last day, yyyy-MM-dd, included; default today.")] string? to = null,
        [Description("IANA time zone the days are in, such as Europe/Amsterdam; default the server's.")] string? timeZone = null,
        CancellationToken ct = default)
    {
        var vehicle = await context.VehicleAsync(vin, ct);
        var vehicleType = context.VehicleType(vehicle);
        var period = context.Period(from, to, timeZone, VehicleEndpoints.DefaultStatisticsDays, MaxDailyDays);

        var days = await telemetry.GetDailyStatsAsync(vehicle.Id, period.First, period.Last, period.Zone, period.Today, ct);
        var energyScale = await context.EnergyScaleAsync(vehicle, telemetry, ct);
        return new McpDailyStats(period.First, period.Last, vehicleType, [.. days.Select(d => McpDay.From(d, vehicleType, energyScale))]);
    }

    [McpServerTool(Name = "get_tyre_health", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The tyres over the last 30 days: each day's pressures in bar, how each tyre moved against the other three over the last two weeks, and which ones are losing air by the slow-puncture alert's rule.")]
    public async Task<McpTyreHealth> GetTyreHealth(
        [Description("The car's VIN; leave out when there is one car.")] string? vin = null,
        [Description("IANA time zone the days are in, such as Europe/Amsterdam; default the server's.")] string? timeZone = null,
        CancellationToken ct = default)
    {
        var vehicle = await context.VehicleAsync(vin, ct);
        var zone = context.Zone(timeZone);
        var today = ZoneTime.DateOf(context.UtcNow, zone);
        var history = await VehicleEndpoints.GetTyreHistoryAsync(vehicle, telemetry, context.Defaults, zone, today, ct);

        return new McpTyreHealth(
            history.Losing,
            history.Trend is { } trend
                ? new McpTyreChanges(Math.Round(trend.FrontLeft, 3), Math.Round(trend.FrontRight, 3), Math.Round(trend.RearLeft, 3), Math.Round(trend.RearRight, 3), trend.Days)
                : null,
            history.TrendDays,
            [.. history.Days
                .Select(d => (d.Date, Bar: McpTyrePressures.From(d.TyrePressureFrontLeft, d.TyrePressureFrontRight, d.TyrePressureRearLeft, d.TyrePressureRearRight)))
                .Where(d => d.Bar is not null)
                .Select(d => new McpTyreDay(d.Date, d.Bar!))]);
    }
}

/// <summary>
/// A period added up the way the statistics page and the summary notifications do it
/// (<see cref="DrivingSummary"/>). <c>EnergyMissesDriving</c> is true when a day with driving had no
/// figure of what it used, so the energy or fuel is less than the distance took. Charges are absent for a plain hybrid, climate when the car
/// reported nothing in the period.
/// </summary>
internal sealed record McpPeriodSummary(
    DateOnly From,
    DateOnly To,
    int Days,
    string VehicleType,
    int Trips,
    double DistanceKm,
    double? EnergyKwh,
    double? FuelLitres,
    double? Consumption,
    string? ConsumptionUnit,
    bool? EnergyMissesDriving,
    int? Charges,
    double? EnergyChargedKwh,
    int? ClimateOnPercent);

internal sealed record McpDailyStats(DateOnly From, DateOnly To, string VehicleType, IReadOnlyList<McpDay> Days);

internal sealed record McpDay(
    DateOnly Date,
    double? DistanceKm,
    double? EnergyKwh,
    double? FuelLitres,
    double? PerHundredKm,
    double? BatteryPercent,
    double? FuelPercent,
    double? Battery12VLowVolts,
    double? OutsideTemperatureC)
{
    public static McpDay From(DailyStat d, string vehicleType, double? energyScale = 1)
    {
        var used = DrivingSummary.DayUsed(d, vehicleType, energyScale);
        var fuel = DrivingSummary.CountsFuel(vehicleType);
        double? perHundred = used is { } u && d.DistanceKm is >= DrivingSummary.MinEfficiencyKm ? u / d.DistanceKm.Value * 100 : null;
        return new(
            d.Date,
            McpTime.Round(d.DistanceKm, 1),
            fuel ? null : McpTime.Round(used, 2),
            fuel ? McpTime.Round(used, 2) : null,
            McpTime.Round(perHundred, 1),
            McpTime.Round(d.EvSocPercent, 0),
            // A BEV has no tank: whatever it sends there means nothing.
            vehicleType == "bev" ? null : McpTime.Round(d.FuelLevelPercent, 0),
            McpTime.Round(d.BatteryVoltageLow, 2),
            McpTime.Round(d.ExteriorTemperature, 1));
    }
}

/// <summary>
/// <c>Losing</c> names the tyres losing air (frontLeft, rearRight, ...). <c>ChangeVsOthersBar</c>
/// is each tyre's change against the mean of the other three over <c>TrendDays</c>, which cancels
/// out the weather.
/// </summary>
internal sealed record McpTyreHealth(
    IReadOnlyList<string> Losing, McpTyreChanges? ChangeVsOthersBar, int TrendDays, IReadOnlyList<McpTyreDay> Days);

internal sealed record McpTyreChanges(double FrontLeft, double FrontRight, double RearLeft, double RearRight, int Days);

internal sealed record McpTyreDay(DateOnly Date, McpTyrePressures PressuresBar);
