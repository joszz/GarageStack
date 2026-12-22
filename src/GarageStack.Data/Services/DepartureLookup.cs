using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Data.Services;

/// <summary>
/// The usual departures from one of a car's places, learned afresh from its recent trips
/// (<see cref="DeparturePattern"/>). The API asks when a schedule is saved and for the form's
/// preview, the Worker when it moves a schedule on to its next run, and both for the frost warning
/// and the defrost it offers.
/// </summary>
public sealed class DepartureLookup(ICommutePlaceRepository places, IDepartureSource departures)
{
    /// <summary>The usual departures from the car's place <paramref name="placeId"/>; none when it has no such place.</summary>
    public async Task<UsualDepartures> ForPlaceAsync(
        int vehicleId, int? placeId, TimeZoneInfo zone, DateTime nowUtc, CancellationToken ct = default)
    {
        if (placeId is not { } id) return UsualDepartures.None;
        var place = (await places.ListAsync(vehicleId, ct)).FirstOrDefault(p => p.Id == id);
        return place is null ? UsualDepartures.None : await ForPlaceAsync(place, zone, nowUtc, ct);
    }

    /// <summary>The usual departures from <paramref name="place"/>.</summary>
    public async Task<UsualDepartures> ForPlaceAsync(
        CommutePlace place, TimeZoneInfo zone, DateTime nowUtc, CancellationToken ct = default)
    {
        // A day more than the pattern looks at, so the first day of the window is there whole in any zone.
        var seen = await departures.DeparturesAsync(place, nowUtc - DeparturePattern.History - TimeSpan.FromDays(1), nowUtc, ct);
        return DeparturePattern.Learn(seen, zone, nowUtc);
    }

    /// <summary>
    /// The car's next usual departure from the saved place it is parked at, within the coming week;
    /// null when it is not parked at one, or that place has no routine.
    /// </summary>
    public async Task<NextDeparture?> NextFromParkedPlaceAsync(
        Vehicle vehicle, TimeZoneInfo zone, DateTime nowUtc, CancellationToken ct = default)
    {
        if (vehicle is not { ParkedLatitude: { } lat, ParkedLongitude: { } lon }) return null;
        // Home comes first in the list, so where a work place overlaps home, home is where the car is.
        var place = (await places.ListAsync(vehicle.Id, ct)).FirstOrDefault(p => CommuteRule.IsWithin(p, lat, lon));
        if (place is null) return null;

        var usual = await ForPlaceAsync(place, zone, nowUtc, ct);
        return ClimateScheduleCalendar.NextRunBeforeDepartureUtc(usual, 0, ClimateScheduleDays.None, zone, nowUtc) is { } departure
            ? new NextDeparture(place, departure)
            : null;
    }
}
