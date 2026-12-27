using System.Globalization;
using GarageStack.Api.Endpoints;
using GarageStack.Core.Configuration;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using ModelContextProtocol;

namespace GarageStack.Api.Mcp;

/// <summary>
/// What every MCP tool starts from: which car, which days, and the clock. Mistakes come back as an
/// <see cref="McpException"/>, whose message the client hands to its model, so each one says what
/// to send instead: a small local model recovers from "pass vin, one of ..." where a bare error
/// would end the conversation.
/// </summary>
internal sealed class McpContext(IVehicleRepository vehicles, VehicleDefaults defaults, TimeProvider clock)
{
    public TimeProvider Clock => clock;

    public DateTime UtcNow => clock.GetUtcNow().UtcDateTime;

    /// <summary>The car a VIN names; without one, the only car there is.</summary>
    public async Task<Vehicle> VehicleAsync(string? vin, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(vin))
            return await vehicles.GetByVinAsync(vin.Trim().ToUpperInvariant(), ct)
                ?? throw new McpException($"No car has VIN {vin.Trim()}. Call list_vehicles for the VINs there are.");

        var all = await vehicles.GetAllAsync(ct);
        return all.Count switch
        {
            1 => all[0],
            0 => throw new McpException("GarageStack has no car yet: none has reported through the gateway."),
            _ => throw new McpException($"There are {all.Count} cars, so pass vin, one of: {string.Join(", ", all.Select(v => v.Vin))}."),
        };
    }

    /// <summary>The drivetrain to treat the car as (hev, phev, bev or unknown): the user's override, else the detected one.</summary>
    public string VehicleType(Vehicle vehicle) => VehicleSettingsResolver.Resolve(vehicle, defaults).VehicleType;

    /// <summary>What the car's kWh figures are multiplied by to fit its real pack (<see cref="DrivingSummary.EnergyScale"/>).</summary>
    public async Task<double?> EnergyScaleAsync(Vehicle vehicle, ITelemetryRepository telemetry, CancellationToken ct)
    {
        var settings = VehicleSettingsResolver.Resolve(vehicle, defaults);
        var reported = await telemetry.GetBatteryLevelAtAsync(vehicle.Id, UtcNow, ct);
        return DrivingSummary.EnergyScale(settings.VehicleType, settings.HvBatteryCapacityKwh, reported?.HvTotalCapacityKwh);
    }

    public VehicleDefaults Defaults => defaults;

    /// <summary>The zone named, or the deployment's own (its TZ) when none is.</summary>
    public TimeZoneInfo Zone(string? timeZone) =>
        DateRange.TryFindZone(timeZone, clock.LocalTimeZone, out var zone)
            ? zone
            : throw new McpException(VehicleEndpoints.UnknownTimeZone.Message);

    /// <summary>
    /// Whole local days from <paramref name="from"/> to <paramref name="to"/>, both included, by
    /// the same rules as the REST endpoints (<see cref="DateRange.TryResolveDays"/>).
    /// </summary>
    public McpPeriod Period(string? from, string? to, string? timeZone, int defaultDays, int maxDays)
    {
        var zone = Zone(timeZone);
        var today = ZoneTime.DateOf(UtcNow, zone);
        if (DateRange.TryResolveDays(ParseDay(from, nameof(from)), ParseDay(to, nameof(to)), today, defaultDays, maxDays,
                out var first, out var last) is { } error)
            throw new McpException(error.Message);
        return new McpPeriod(zone, today, first, last);
    }

    // Lenient: a model sends "2026-12-01", but also "2026-12-01T00:00:00Z" or "2026-12-01 08:00".
    internal static DateOnly? ParseDay(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = value.Trim();
        if (DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            return day;
        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var moment))
            return DateOnly.FromDateTime(moment.DateTime);
        throw new McpException($"{name} must be a date as yyyy-MM-dd, such as 2026-12-01.");
    }
}

/// <summary>A period of whole local days, both ends included, and the zone they are days in.</summary>
internal sealed record McpPeriod(TimeZoneInfo Zone, DateOnly Today, DateOnly First, DateOnly Last)
{
    /// <summary>The period as a [start, end) UTC range, from the first day's midnight to the one after the last.</summary>
    public (DateTime Start, DateTime End) Utc => DailyStatsBuilder.UtcRange(First, Last, Zone);

    public int Days => Last.DayNumber - First.DayNumber + 1;

    public DateTimeOffset Local(DateTime utc) => McpTime.Local(utc, Zone);

    public DateTimeOffset? Local(DateTime? utc) => utc is { } value ? McpTime.Local(value, Zone) : null;
}

internal static class McpTime
{
    /// <summary>
    /// A UTC time as the wall clock in <paramref name="zone"/> showed it, with its offset: what a
    /// model reads right. To the second: the digits after it only cost tokens.
    /// </summary>
    public static DateTimeOffset Local(DateTime utc, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(
            new DateTimeOffset(DateTime.SpecifyKind(utc.AddTicks(-(utc.Ticks % TimeSpan.TicksPerSecond)), DateTimeKind.Utc)), zone);

    public static DateTimeOffset? Local(DateTime? utc, TimeZoneInfo zone) => utc is { } value ? Local(value, zone) : null;

    /// <summary>Rounded for a model to read: more digits only cost tokens.</summary>
    public static double? Round(double? value, int digits) => value is { } v && double.IsFinite(v) ? Math.Round(v, digits) : null;
}
