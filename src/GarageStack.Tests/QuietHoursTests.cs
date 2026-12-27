using GarageStack.Core.Helpers;

namespace GarageStack.Tests;

public class QuietHoursTests
{
    private static readonly TimeZoneInfo Amsterdam = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(7, 59, true)]
    [InlineData(8, 0, false)]
    [InlineData(23, 59, false)]
    public void TheyLastFromMidnightUntilEight(int hour, int minute, bool quiet) =>
        Assert.Equal(quiet, QuietHours.Include(new DateTime(2026, 12, 25, hour, minute, 0)));

    // 23:30 UTC is half past midnight in Amsterdam, and 07:00 UTC eight o'clock.
    [Theory]
    [InlineData(23, 30, true)]
    [InlineData(6, 59, true)]
    [InlineData(7, 0, false)]
    public void TheyGoByTheServersClock(int hourUtc, int minute, bool quiet) =>
        Assert.Equal(quiet, QuietHours.AreNow(
            new FixedTimeProvider(new DateTimeOffset(2026, 12, 25, hourUtc, minute, 0, TimeSpan.Zero)) { Zone = Amsterdam }));
}
