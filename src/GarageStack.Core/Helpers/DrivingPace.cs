namespace GarageStack.Core.Helpers;

/// <summary>An odometer reading and when the car reported it (UTC).</summary>
public sealed record OdometerReading(DateTime At, double Km);

/// <summary>
/// How far the car is driven a day, from its own odometer, and what that says about a service due by
/// distance: around when it will come due.
/// </summary>
public static class DrivingPace
{
    /// <summary>How far back the pace goes: a season, so a holiday or a quiet week does not set it.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromDays(90);

    /// <summary>With less history than this, a few trips would pass for a habit.</summary>
    public static readonly TimeSpan ShortestHistory = TimeSpan.FromDays(14);

    // Further ahead than this the date says nothing, and a car that hardly moves would count in decades.
    private const int FurthestAheadDays = 5 * 365;

    /// <summary>The kilometres a day since <paramref name="first"/>, or null while there is too little to go by.</summary>
    public static double? KmPerDay(OdometerReading? first, double? currentKm, DateTime nowUtc)
    {
        if (first is null || currentKm is not { } now || nowUtc - first.At < ShortestHistory) return null;
        var driven = now - first.Km;
        return driven > 0 ? driven / (nowUtc - first.At).TotalDays : null;
    }

    /// <summary>
    /// The day the remaining distance is driven at this pace. Null when it is driven already, when the
    /// pace is not known, or when it lies more than five years ahead.
    /// </summary>
    public static DateOnly? DayReached(double? kmRemaining, double? kmPerDay, DateTime nowUtc)
    {
        if (kmRemaining is not > 0 || kmPerDay is not > 0) return null;
        var days = kmRemaining.Value / kmPerDay.Value;
        return days <= FurthestAheadDays ? DateOnly.FromDateTime(nowUtc.AddDays(Math.Ceiling(days))) : null;
    }
}
