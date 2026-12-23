namespace GarageStack.Core.Helpers;

/// <summary>
/// The evening before the car usually leaves: when a warning about that departure goes out. It
/// goes by how far ahead the departure is rather than by the clock, so it lands in the evening
/// whatever the time zone, and still leaves the night to act on it.
/// </summary>
public static class DepartureEve
{
    /// <summary>The nearest a departure may be when the warning goes out.</summary>
    public static readonly TimeSpan EarliestAhead = TimeSpan.FromHours(10);

    /// <summary>The furthest a departure may be when the warning goes out.</summary>
    public static readonly TimeSpan LatestAhead = TimeSpan.FromHours(14);

    /// <summary>Whether <paramref name="departureUtc"/> is far enough ahead, and near enough, to warn about now.</summary>
    public static bool InWindow(DateTime departureUtc, DateTime nowUtc) =>
        departureUtc - nowUtc >= EarliestAhead && departureUtc - nowUtc <= LatestAhead;

    /// <summary>
    /// Since when a warning about <paramref name="departureUtc"/> may have gone out: one sent since
    /// then was about this departure, so it is sent once.
    /// </summary>
    public static DateTime WarnedSince(DateTime departureUtc) => departureUtc - LatestAhead;
}
