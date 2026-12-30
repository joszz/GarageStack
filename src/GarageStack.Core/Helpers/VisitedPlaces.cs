using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// Where a car goes, worked out from where its trips ended: the visits to each place, and how long
/// the car stood there. A saved place takes the ends within its own radius, by the rule that labels
/// trips (<see cref="CommuteRule.NearestPlace"/>). Any other ends lie at the same place when they are
/// within <see cref="SameSpotMeters"/> of where the car first stopped there. Nothing of it is stored,
/// so a trip that is edited, joined or hidden, and a place that is saved, show here at once.
/// </summary>
public static class VisitedPlaces
{
    /// <summary>Two ends this near are one place: a car park is wide, and a parked car's fix strays.</summary>
    public const int SameSpotMeters = 150;

    // Shorter than this, from a place back to the same place, is the car being moved, not a drive.
    private const double MovedKm = 1;

    // A trip that starts further than this from where the last one ended means a drive was missed, so
    // nobody knows when the car left.
    private const int LeftFromMeters = 1000;

    /// <summary>The places visited, the most visited first, and among as many visits the latest first.</summary>
    /// <param name="trips">
    /// The trips from the start of the period on, hidden ones and those after the period included:
    /// they are no visits themselves, but they end the stay before them.
    /// </param>
    /// <param name="saved">The car's saved places.</param>
    /// <param name="until">The end of the period: a trip that started then or later is no visit.</param>
    public static IReadOnlyList<VisitedPlace> List(
        IEnumerable<TripLogEntry> trips, IReadOnlyList<CommutePlace> saved, DateTime until) =>
        [.. Group(trips, saved, until)
            .Select(ToPlace)
            .OrderByDescending(p => p.Visits)
            .ThenByDescending(p => p.LastVisitAt)];

    /// <summary>
    /// The visits to the place the trip <paramref name="tripId"/> ended at, newest first, or null when
    /// that trip is none of the visits. Takes the same trips and places as <see cref="List"/>.
    /// </summary>
    public static IReadOnlyList<PlaceVisit>? VisitsTo(
        long tripId, IEnumerable<TripLogEntry> trips, IReadOnlyList<CommutePlace> saved, DateTime until) =>
        Group(trips, saved, until).FirstOrDefault(p => p.Visits.Any(v => v.Trip.Id == tripId)) is { } place
            ? [.. place.Visits
                .Select(v => new PlaceVisit(
                    v.Trip.Id, v.Trip.StartedAt, v.Trip.EndedAt, v.StayMinutes, RouteRunSummary.LoggedDistanceKm(v.Trip)))
                .Reverse()]
            : null;

    private static List<Spot> Group(IEnumerable<TripLogEntry> trips, IReadOnlyList<CommutePlace> saved, DateTime until)
    {
        var spots = new List<Spot>();
        foreach (var visit in Visits(trips, until))
        {
            var (latitude, longitude) = (visit.Trip.EndLatitude, visit.Trip.EndLongitude);
            var place = CommuteRule.NearestPlace(latitude, longitude, saved);
            var spot = place is not null
                ? spots.Find(s => s.Saved?.Id == place.Id)
                : spots
                    .Where(s => s.Saved is null && GeoHelper.IsWithin(s.Latitude, s.Longitude, SameSpotMeters, latitude, longitude))
                    .MinBy(s => GeoHelper.Haversine(s.Latitude, s.Longitude, latitude, longitude));
            if (spot is null)
            {
                spot = new Spot(place?.Latitude ?? latitude, place?.Longitude ?? longitude, place);
                spots.Add(spot);
            }
            spot.Visits.Add(visit);
        }
        return spots;
    }

    // Oldest first.
    private static List<Visit> Visits(IEnumerable<TripLogEntry> trips, DateTime until)
    {
        var visits = new List<Visit>();
        Visit? standing = null;
        foreach (var trip in trips.OrderBy(t => t.StartedAt).ThenBy(t => t.Id))
        {
            if (standing is not null)
            {
                if (IsMovedAt(standing.Trip, trip)) continue;
                standing.StayMinutes = StayMinutes(standing.Trip, trip);
            }
            standing = trip.IsHidden || trip.StartedAt >= until ? null : new Visit(trip);
            if (standing is not null) visits.Add(standing);
        }
        return visits;
    }

    private static bool IsMovedAt(TripLogEntry arrived, TripLogEntry next) =>
        !next.IsUnseen
        && RouteRunSummary.LoggedDistanceKm(next) < MovedKm
        && GeoHelper.IsWithin(arrived.EndLatitude, arrived.EndLongitude, SameSpotMeters, next.StartLatitude, next.StartLongitude)
        && GeoHelper.IsWithin(arrived.EndLatitude, arrived.EndLongitude, SameSpotMeters, next.EndLatitude, next.EndLongitude);

    // A drive nobody saw starts when the car was last seen standing and ends when it was next seen,
    // so neither says when it left or arrived.
    private static double? StayMinutes(TripLogEntry arrived, TripLogEntry next) =>
        arrived.IsUnseen || next.IsUnseen || next.StartedAt < arrived.EndedAt
        || !GeoHelper.IsWithin(arrived.EndLatitude, arrived.EndLongitude, LeftFromMeters, next.StartLatitude, next.StartLongitude)
            ? null
            : (next.StartedAt - arrived.EndedAt).TotalMinutes;

    private static VisitedPlace ToPlace(Spot spot)
    {
        var latest = spot.Visits[^1].Trip;
        var stays = spot.Visits.Select(v => v.StayMinutes).OfType<double>().ToList();
        return new VisitedPlace(
            latest.Id,
            spot.Latitude,
            spot.Longitude,
            spot.Saved is { } saved ? new SavedPlaceName(saved.Id, saved.Kind, saved.Label) : null,
            // Fixes stray over a few house numbers: the one most visits agree on, the latest of equals.
            spot.Visits
                .Select(v => v.Trip.EndPlace)
                .Where(address => address is { IsEmpty: false })
                .Reverse()
                .GroupBy(address => address)
                .MaxBy(same => same.Count())?.Key,
            spot.Visits.Count,
            latest.EndedAt,
            stays.Count == 0 ? null : RouteRunSummary.Median(stays));
    }

    private sealed record Spot(double Latitude, double Longitude, CommutePlace? Saved)
    {
        public List<Visit> Visits { get; } = [];
    }

    private sealed class Visit(TripLogEntry trip)
    {
        public TripLogEntry Trip { get; } = trip;
        public double? StayMinutes { get; set; }
    }
}
