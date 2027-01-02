using System.ComponentModel;
using System.Text.Json;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using ModelContextProtocol.Server;

namespace GarageStack.Api.Mcp;

/// <summary>When the car warms up or cools down by itself.</summary>
[McpServerToolType]
internal sealed class ClimateScheduleTools(
    McpContext context, IClimateScheduleRepository schedules, ICommutePlaceRepository places)
{
    [McpServerTool(Name = "get_climate_schedules", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The climate schedules the driver set, which warm up, cool or defrost the car by themselves: the days (none: it runs once), the start time or how long before the usual departure from a place, what it switches on, the outside temperature it needs, when it runs next and how the last run went. Times are in each schedule's own timeZone. Only reads: it cannot start climate or change a schedule.")]
    public async Task<McpClimateSchedules> GetClimateSchedules(
        [Description("The car's VIN; leave out when there is one car.")] string? vin = null,
        CancellationToken ct = default)
    {
        var vehicle = await context.VehicleAsync(vin, ct);
        var found = await schedules.ListAsync(vehicle.Id, ct);
        var saved = found.Any(s => s.PlaceId is not null) ? await places.ListAsync(vehicle.Id, ct) : [];
        return new McpClimateSchedules(
            [.. found.Select(s => McpClimateSchedule.From(s, saved.FirstOrDefault(p => p.Id == s.PlaceId), context.UtcNow))]);
    }
}

internal sealed record McpClimateSchedules(IReadOnlyList<McpClimateSchedule> Schedules);

/// <summary>
/// A climate schedule. <c>StartTime</c> for one at a set time, <c>MinutesBeforeDeparture</c> and
/// <c>DepartureFrom</c> for one that follows when the car usually leaves. What is off is left out.
/// </summary>
internal sealed record McpClimateSchedule(
    string? Name,
    bool Enabled,
    IReadOnlyList<string> Days,
    string? StartTime,
    int? MinutesBeforeDeparture,
    string? DepartureFrom,
    string TimeZone,
    string Mode,
    int? TemperatureC,
    bool? RearDefroster,
    int? SeatLeftLevel,
    int? SeatRightLevel,
    int DurationMinutes,
    double? OnlyBelowC,
    double? OnlyAboveC,
    DateTimeOffset? NextRun,
    DateTimeOffset? SkippedRun,
    DateTimeOffset? LastRun,
    string? LastRunOutcome,
    string? LastRunFailedCommand,
    string? LastRunDetail)
{
    public static McpClimateSchedule From(ClimateSchedule s, CommutePlace? place, DateTime nowUtc)
    {
        var zone = ZoneTime.FindOrUtc(s.TimeZoneId);
        return new McpClimateSchedule(
            s.Name,
            s.Enabled,
            [.. s.Days.ToIsoDays().Select(iso => ((DayOfWeek)(iso % 7)).ToString().ToLowerInvariant())],
            s.StartsBeforeDeparture ? null : TimeOfDayText.ToText(s.StartTime),
            s.DepartureLeadMinutes,
            place is null ? null : place.Label ?? place.Kind.ToString().ToLowerInvariant(),
            s.TimeZoneId,
            s.Mode switch
            {
                ClimateScheduleMode.FanOnly => "fanOnly",
                ClimateScheduleMode.FrontDefrost => "frontDefrost",
                _ => "climate",
            },
            s.Mode == ClimateScheduleMode.On ? s.TemperatureC : null,
            s.RearDefroster ? true : null,
            s.SeatLeftLevel > 0 ? s.SeatLeftLevel : null,
            s.SeatRightLevel > 0 ? s.SeatRightLevel : null,
            s.DurationMinutes,
            McpTime.Round(s.OnlyBelowC, 1),
            McpTime.Round(s.OnlyAboveC, 1),
            McpTime.Local(s.NextRunUtc, zone),
            // Once its time has passed a skipped run means nothing any more.
            s.SkippedRunUtc > nowUtc ? McpTime.Local(s.SkippedRunUtc, zone) : null,
            McpTime.Local(s.LastRunAt, zone),
            s.LastRunOutcome is { } outcome ? JsonNamingPolicy.CamelCase.ConvertName(outcome.ToString()) : null,
            s.LastRunFailedCommand,
            s.LastRunDetail);
    }
}
