using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// When a car left at a saved place is worth a reminder to plug it in: the place asks for one
/// (<see cref="CommutePlace.PlugInBelowPercent"/>), the car can charge, its charge is below that
/// level, and the charger is not connected.
/// </summary>
public static class PlugInReminder
{
    /// <summary>
    /// The place among <paramref name="places"/> the car is parked at that asks for a reminder, or
    /// null. Home comes first in the list, so where a work place overlaps home, home is where the car is.
    /// </summary>
    public static CommutePlace? PlaceAt(IEnumerable<CommutePlace> places, double latitude, double longitude) =>
        places.FirstOrDefault(p => p.PlugInBelowPercent is not null && CommuteRule.IsWithin(p, latitude, longitude));

    /// <summary>
    /// Whether <paramref name="latest"/>, the car's newest state, says it is not plugged in below the
    /// place's level. A charger the car has not reported on is not taken to be missing.
    /// </summary>
    public static bool IsDue(TelemetrySnapshot latest, CommutePlace place) =>
        place.PlugInBelowPercent is { } below
        && latest.ChargerConnected == false
        && latest.EvSocPercent < below;
}
