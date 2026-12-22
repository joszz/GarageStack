using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Data.Demo;

/// <summary>
/// The demo car's weekday routine: it leaves home between 07:35 and 07:55, Amsterdam time, every
/// weekday, and keeps no routine anywhere else. The curated demo trips are the days out a visitor
/// clicks through; this is the commute around them that a departure schedule learns from.
/// </summary>
public sealed class DemoDepartureSource : IDepartureSource
{
    public Task<IReadOnlyList<DateTime>> DeparturesAsync(
        CommutePlace place, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
    {
        if (place.Kind != CommutePlaceKind.Home) return Task.FromResult<IReadOnlyList<DateTime>>([]);

        var zone = ApkReminder.DutchZone;
        var departures = new List<DateTime>();
        for (var date = ZoneTime.DateOf(fromUtc, zone); date <= ZoneTime.DateOf(toUtc, zone); date = date.AddDays(1))
        {
            if (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
            var minute = 35 + date.DayNumber * 7 % 21;
            var utc = ZoneTime.WallClockToUtc(date.ToDateTime(new TimeOnly(7, minute)), zone);
            if (utc >= fromUtc && utc < toUtc) departures.Add(utc);
        }
        return Task.FromResult<IReadOnlyList<DateTime>>(departures);
    }
}
