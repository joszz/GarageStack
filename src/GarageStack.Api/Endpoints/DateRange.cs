namespace GarageStack.Api.Endpoints;

/// <summary>The from/to window the statistics and trip endpoints read their data in.</summary>
internal static class DateRange
{
    /// <summary>
    /// The longest period the statistics read at once: ten years, longer than any install has
    /// recorded. Only what is summarised per day or per trip may ask for it.
    /// </summary>
    internal static readonly TimeSpan LongestStatisticsSpan = TimeSpan.FromDays(3660);

    /// <summary>
    /// Resolves the [start, end) UTC range for a from/to query: defaults the missing bound (end to
    /// <paramref name="now"/>, start to end - defaultSpan) and clamps the span to maxSpan. Returns a 400 IResult if
    /// the resulting range is inverted, or a bound lies outside the years any data can be from.
    /// </summary>
    internal static IResult? TryResolve(
        DateTimeOffset? from, DateTimeOffset? to, TimeSpan defaultSpan, TimeSpan maxSpan, DateTime now,
        out DateTime start, out DateTime end)
    {
        end = to?.UtcDateTime ?? now;
        start = from?.UtcDateTime ?? end;
        if (!IsUsable(DateOnly.FromDateTime(start)) || !IsUsable(DateOnly.FromDateTime(end)))
            return ApiProblems.BadRequest(OutsideCalendar);

        if (from is null) start = end - defaultSpan;

        if (start >= end)
            return ApiProblems.BadRequest("range.inverted", "from must be before to");

        if (end - start > maxSpan)
            start = end - maxSpan;

        return null;
    }

    /// <summary>
    /// Resolves a period of whole local days, both ends included: the last day defaults to
    /// <paramref name="today"/> and never goes past it, the first to <paramref name="defaultDays"/>
    /// days before, and the period is cut to its last <paramref name="maxDays"/> days. The error
    /// when the first day falls after the last, or a day lies outside the years any data can be from.
    /// </summary>
    internal static ValidationError? TryResolveDays(
        DateOnly? from, DateOnly? to, DateOnly today, int defaultDays, int maxDays,
        out DateOnly first, out DateOnly last)
    {
        last = to is { } end && end < today ? end : today;
        first = from ?? last;
        if (!IsUsable(first) || !IsUsable(last)) return OutsideCalendar;

        first = from ?? last.AddDays(-(defaultDays - 1));

        if (first > last)
            return new("range.inverted", "from must not be after to");

        if (last.DayNumber - first.DayNumber >= maxDays)
            first = last.AddDays(-(maxDays - 1));

        return null;
    }

    // The calendar's own ends leave no room to count back a period, or to look past it. No data is
    // older than the cars, and a period may run on a little past today, whatever the clock says.
    private static readonly ValidationError OutsideCalendar =
        new("range.outsideCalendar", "from and to must lie between the years 1900 and 9000");

    private static bool IsUsable(DateOnly day) => day.Year is >= 1900 and <= 9000;

    /// <summary>An IANA time zone by its name, or <paramref name="fallback"/> when none is given; false for a name no zone has.</summary>
    internal static bool TryFindZone(string? timeZone, TimeZoneInfo fallback, out TimeZoneInfo zone)
    {
        if (string.IsNullOrWhiteSpace(timeZone))
        {
            zone = fallback;
            return true;
        }

        return TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out zone!);
    }
}
