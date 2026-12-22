using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Data.Services;

/// <summary>How booking the frost warning's defrost went.</summary>
public enum DefrostBookingOutcome
{
    /// <summary>A one-off front defrost was booked before the departure.</summary>
    Booked,

    /// <summary>A switched-on schedule already runs shortly before the departure; nothing was added.</summary>
    AlreadyCovered,

    /// <summary>The car is not parked at a saved place it leaves at a usual time.</summary>
    NoDeparture,

    /// <summary>The car has as many schedules as it may.</summary>
    LimitReached,
}

/// <summary>The outcome, with the schedule booked or the one that already covers the departure.</summary>
public sealed record DefrostBooking(DefrostBookingOutcome Outcome, ClimateSchedule? Schedule = null);

/// <summary>
/// What the frost warning's button does (<see cref="NotificationActions.FrostDefrost"/>): a one-off
/// front defrost, <see cref="ClimateScheduleLimits.DefaultLeadMinutes"/> before the car usually
/// leaves the place it is parked at. The departure is looked up again rather than carried in the
/// notification, in the server's time zone as the Worker's warning learned it, so a button pressed
/// late still books the departure that comes next.
/// </summary>
public sealed class FrostDefrostBooker(IClimateScheduleRepository schedules, DepartureLookup departures, TimeProvider clock)
{
    public async Task<DefrostBooking> BookAsync(Vehicle vehicle, int durationMinutes, CancellationToken ct = default)
    {
        var zone = clock.LocalTimeZone;
        var now = clock.GetUtcNow().UtcDateTime;
        if (await departures.NextFromParkedPlaceAsync(vehicle, zone, now, ct) is not { } next)
            return new(DefrostBookingOutcome.NoDeparture);

        // Pressed twice, or with a schedule already set for that morning: nothing more to book.
        var existing = await schedules.ListAsync(vehicle.Id, ct);
        if (existing.FirstOrDefault(s => FrostWarning.Covered([s], next.DepartureUtc)) is { } covering)
            return new(DefrostBookingOutcome.AlreadyCovered, covering);
        if (existing.Count >= ClimateScheduleLimits.MaxPerVehicle)
            return new(DefrostBookingOutcome.LimitReached);

        var start = FrostWarning.DefrostStartUtc(next.DepartureUtc);
        var schedule = await schedules.AddAsync(new ClimateSchedule
        {
            VehicleId = vehicle.Id,
            Enabled = true,
            // Once: no weekday, so it switches itself off after the run.
            Days = ClimateScheduleDays.None,
            StartTime = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(start, zone)),
            TimeZoneId = ZoneTime.IanaId(zone),
            Mode = ClimateScheduleMode.FrontDefrost,
            DurationMinutes = durationMinutes,
            NextRunUtc = start,
        }, ct);
        return new(DefrostBookingOutcome.Booked, schedule);
    }
}
