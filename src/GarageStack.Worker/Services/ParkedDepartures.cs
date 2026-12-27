using System.Collections.Concurrent;
using GarageStack.Core.Helpers;
using GarageStack.Core.Models;
using GarageStack.Data.Services;

namespace GarageStack.Worker.Services;

/// <summary>
/// The next usual departure of each parked car, kept for a while. Learning it reads eight weeks of
/// trips (<see cref="DepartureLookup"/>), and the checks that ask for it look every few minutes at a
/// car that stands still and so has no new trip to learn from.
/// </summary>
public sealed class ParkedDepartures
{
    /// <summary>
    /// How long an answer is kept, at most: a place added or moved in the settings counts within it.
    /// Short against the four hours a warning about a departure has to go out in (<see cref="DepartureEve"/>).
    /// </summary>
    internal static readonly TimeSpan KeptFor = TimeSpan.FromHours(1);

    private readonly ConcurrentDictionary<int, Kept> _kept = new();

    private sealed record Kept(Parking Parking, DateTime LearnedAt, NextDeparture? Next);

    // Parked again, or its position came in later: another parking, asked for afresh.
    private readonly record struct Parking(DateTime? Since, double? Latitude, double? Longitude);

    /// <summary>
    /// The car's next usual departure from the saved place it is parked at, as
    /// <see cref="DepartureLookup.NextFromParkedPlaceAsync"/> answers it.
    /// </summary>
    public async Task<NextDeparture?> NextAsync(
        Vehicle vehicle, DepartureLookup departures, TimeZoneInfo zone, DateTime nowUtc, CancellationToken ct)
    {
        var parking = new Parking(vehicle.LastParkedAt, vehicle.ParkedLatitude, vehicle.ParkedLongitude);
        if (_kept.TryGetValue(vehicle.Id, out var kept) && kept.Parking == parking && nowUtc - kept.LearnedAt < KeptFor)
            return kept.Next;

        var next = await departures.NextFromParkedPlaceAsync(vehicle, zone, nowUtc, ct);
        _kept[vehicle.Id] = new Kept(parking, nowUtc, next);
        return next;
    }
}
