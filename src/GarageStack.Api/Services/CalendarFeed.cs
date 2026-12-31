using System.Globalization;
using GarageStack.Core.Helpers;
using GarageStack.Core.Models;
using GarageStack.Data.Services;
using Microsoft.Extensions.Localization;

namespace GarageStack.Api.Services;

/// <summary>
/// The calendar feed's events: the APK expiry date, the date each maintenance item comes due by
/// time, the driver's own reminders, and the climate schedule runs of the next two weeks. Built afresh on every fetch, so a
/// calendar app always has what GarageStack knows now.
/// </summary>
internal static class CalendarFeed
{
    /// <summary>How far ahead climate schedule runs are listed; the app fetches again long before.</summary>
    internal static readonly TimeSpan ClimateHorizon = TimeSpan.FromDays(14);

    // A run shorter than this still shows as a block that can be read in a day view.
    private static readonly TimeSpan ShortestClimateEvent = TimeSpan.FromMinutes(15);

    /// <summary>One car and what the feed reads of it; its RDW lookup from <see cref="RdwLookups.GetCurrentAsync"/>.</summary>
    internal sealed record Car(
        int VehicleId,
        RdwVehicleInfo? Rdw,
        IReadOnlyList<MaintenanceItem> Maintenance,
        IReadOnlyList<Reminder> Reminders,
        IReadOnlyList<ClimateSchedule> ClimateSchedules);

    public static string Build(IEnumerable<Car> cars, DateTime nowUtc, IStringLocalizer<CalendarStrings> strings)
    {
        var calendar = new IcsCalendar(strings["CalendarName"]);
        foreach (var car in cars)
        {
            AddApk(calendar, car, strings);
            AddMaintenance(calendar, car, nowUtc, strings);
            AddReminders(calendar, car);
            AddClimate(calendar, car, nowUtc, strings);
        }
        return calendar.Write(nowUtc);
    }

    private static void AddApk(IcsCalendar calendar, Car car, IStringLocalizer<CalendarStrings> strings)
    {
        if (car.Rdw is not { ApkExpiresOn: { } expiresOn } rdw) return;
        calendar.AddAllDay(Uid("apk", car.VehicleId, expiresOn.ToString("yyyyMMdd", CultureInfo.InvariantCulture)),
            expiresOn, strings["ApkExpires", rdw.LicensePlate]);
    }

    // Only a time interval gives a date; an item due by distance alone has none to show. The date does
    // not depend on the day it is, only the status does, and the feed shows none.
    private static void AddMaintenance(IcsCalendar calendar, Car car, DateTime nowUtc, IStringLocalizer<CalendarStrings> strings)
    {
        foreach (var item in car.Maintenance)
        {
            var due = MaintenanceDueCalculator.Calculate(
                item.IntervalKm, item.IntervalMonths, item.LastServiceDate, item.LastServiceOdometerKm, null, DateOnly.FromDateTime(nowUtc));
            if (due.NextDueDate is not { } dueAt) continue;

            var date = DateOnly.FromDateTime(dueAt);
            calendar.AddAllDay(Uid("maintenance", item.Id, date.ToString("yyyyMMdd", CultureInfo.InvariantCulture)),
                date, strings["MaintenanceDue", item.Name], item.Notes);
        }
    }

    // The day it is for now; a repeating one gets its next event once this one is done.
    private static void AddReminders(IcsCalendar calendar, Car car)
    {
        foreach (var reminder in car.Reminders)
        {
            calendar.AddAllDay(Uid("reminder", reminder.Id, reminder.DueOn.ToString("yyyyMMdd", CultureInfo.InvariantCulture)),
                reminder.DueOn, reminder.Name, reminder.Notes);
        }
    }

    private static void AddClimate(IcsCalendar calendar, Car car, DateTime nowUtc, IStringLocalizer<CalendarStrings> strings)
    {
        var until = nowUtc + ClimateHorizon;
        foreach (var schedule in car.ClimateSchedules)
        {
            if (!schedule.Enabled || !TimeZoneInfo.TryFindSystemTimeZoneById(schedule.TimeZoneId, out var zone)) continue;

            var summary = string.IsNullOrWhiteSpace(schedule.Name)
                ? strings["Climate"].Value
                : strings["ClimateNamed", schedule.Name].Value;
            var description = Describe(schedule, strings);
            var length = TimeSpan.FromMinutes(schedule.DurationMinutes);
            if (length < ShortestClimateEvent) length = ShortestClimateEvent;
            foreach (var run in Runs(schedule, zone, nowUtc, until))
            {
                calendar.AddTimed(Uid("climate", schedule.Id, run.ToString("yyyyMMdd'T'HHmm", CultureInfo.InvariantCulture)),
                    run, length, summary, description);
            }
        }
    }

    /// <summary>
    /// The runs after <paramref name="nowUtc"/> up to <paramref name="untilUtc"/>. A schedule without
    /// weekdays runs once, at the time it holds, and one before the usual departure shows its next
    /// run only; a weekly one at every run up to the horizon, without the one the user skipped.
    /// </summary>
    internal static IEnumerable<DateTime> Runs(ClimateSchedule schedule, TimeZoneInfo zone, DateTime nowUtc, DateTime untilUtc)
    {
        // A one-off, or one before the usual departure: only its next run is known, since the runs
        // after it go by a routine that is still being driven.
        if (schedule.Days == ClimateScheduleDays.None || schedule.StartsBeforeDeparture)
        {
            if (schedule.NextRunUtc is { } once && once > nowUtc && once <= untilUtc) yield return once;
            yield break;
        }

        for (var run = ClimateScheduleCalendar.NextRunUtc(schedule, zone, nowUtc, usual: null);
             run is { } at && at <= untilUtc;
             run = ClimateScheduleCalendar.NextRunUtc(schedule, zone, at, usual: null))
        {
            yield return at;
        }
    }

    private static string Describe(ClimateSchedule schedule, IStringLocalizer<CalendarStrings> strings)
    {
        string mode = schedule.Mode switch
        {
            ClimateScheduleMode.FanOnly => strings["ClimateFanOnly"],
            ClimateScheduleMode.FrontDefrost => strings["ClimateFrontDefrost"],
            _ => strings["ClimateTemperature", schedule.TemperatureC],
        };
        return schedule.OnlyBelowC is null && schedule.OnlyAboveC is null
            ? mode
            : $"{mode}\n{strings["ClimateConditional"]}";
    }

    // Stable per event, so an app updates an event it has rather than adding it again; a new date
    // is a new event, and the old one leaves with the next fetch.
    private static string Uid(string kind, int id, string when) =>
        string.Create(CultureInfo.InvariantCulture, $"{kind}-{id}-{when}@garagestack");
}
