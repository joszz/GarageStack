using GarageStack.Core.Helpers;

namespace GarageStack.Tests;

public class DrivingPaceTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    private static readonly DateOnly Today = new(2026, 12, 24);

    private static OdometerReading Reading(int daysAgo, double km) => new(Now.AddDays(-daysAgo), km);

    [Fact]
    public void KmPerDay_IsTheDistanceOverTheDaysSinceTheFirstReading() =>
        Assert.Equal(40, DrivingPace.KmPerDay(Reading(90, 10_000), 13_600, Now));

    [Fact]
    public void KmPerDay_IsUnknownWithoutEnoughToGoBy()
    {
        Assert.Null(DrivingPace.KmPerDay(null, 13_600, Now));
        Assert.Null(DrivingPace.KmPerDay(Reading(90, 10_000), null, Now));
        Assert.Null(DrivingPace.KmPerDay(Reading(13, 10_000), 13_600, Now));
        // Not driven at all: no pace, rather than never.
        Assert.Null(DrivingPace.KmPerDay(Reading(90, 10_000), 10_000, Now));
    }

    [Fact]
    public void DayReached_CountsWholeDaysAhead()
    {
        Assert.Equal(new DateOnly(2027, 1, 3), DrivingPace.DayReached(400, 40, Today));
        Assert.Equal(new DateOnly(2027, 1, 4), DrivingPace.DayReached(401, 40, Today));
    }

    [Theory]
    [InlineData(null, 40.0)]
    [InlineData(400.0, null)]
    [InlineData(0.0, 40.0)]
    [InlineData(-250.0, 40.0)]
    [InlineData(30_000.0, 1.0)]
    public void DayReached_IsUnknownWhenDrivenAlreadyWithoutAPaceOrTooFarAhead(double? kmRemaining, double? kmPerDay) =>
        Assert.Null(DrivingPace.DayReached(kmRemaining, kmPerDay, Today));
}
