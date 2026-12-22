using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Data.Services;

/// <summary>Departures from a place, read from the saved trips' starts.</summary>
public sealed class TripDepartureSource(ITripRepository trips) : IDepartureSource
{
    public async Task<IReadOnlyList<DateTime>> DeparturesAsync(
        CommutePlace place, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default) =>
        [.. (await trips.GetLogAsync(place.VehicleId, fromUtc, toUtc, ct))
            .Where(trip => !trip.IsHidden && CommuteRule.IsWithin(place, trip.StartLatitude, trip.StartLongitude))
            .Select(trip => trip.StartedAt)];
}
