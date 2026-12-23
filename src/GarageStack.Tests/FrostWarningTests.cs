using GarageStack.Core.Helpers;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

/// <summary>When frost before the usual departure is worth a warning (<see cref="FrostWarning"/>).</summary>
public class FrostWarningTests
{
    private static readonly DateTime Departure = new(2026, 12, 23, 6, 40, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(9.9, false)]
    [InlineData(10, true)]
    [InlineData(12, true)]
    [InlineData(14, true)]
    [InlineData(14.1, false)]
    public void TheWarning_GoesOut10To14HoursBeforeLeaving(double hoursAhead, bool inWindow) =>
        Assert.Equal(inWindow, DepartureEve.InWindow(Departure, Departure.AddHours(-hoursAhead)));

    [Fact]
    public void TheColdest_IsTheLowestHourBetweenNowAndLeaving()
    {
        var now = Departure.AddHours(-12);
        var forecast = new WeatherForecast([
            new WeatherHour(now.AddHours(-3), -9, 0, 0), // before now: past
            new WeatherHour(now, 4, 0, 0),
            new WeatherHour(now.AddHours(8), -2.6, 0, 0),
            new WeatherHour(now.AddHours(9), null, 0, 0),
            new WeatherHour(Departure.AddHours(2), -8, 0, 0), // after leaving: no matter
        ]);

        Assert.Equal(-2.6, FrostWarning.ColdestC(forecast, now, Departure));
        Assert.Null(FrostWarning.ColdestC(new WeatherForecast([]), now, Departure));
    }

    [Theory]
    [InlineData(2.0, true)]
    [InlineData(-5.0, true)]
    [InlineData(2.1, false)]
    [InlineData(null, false)]
    public void NearFreezing_IsFrosty(double? coldest, bool frosty) =>
        Assert.Equal(frosty, FrostWarning.IsFrosty(coldest));

    [Fact]
    public void ASchedule_RunningShortlyBeforeLeaving_CoversIt()
    {
        static ClimateSchedule At(DateTime? run, bool enabled = true) => new() { Enabled = enabled, NextRunUtc = run };

        Assert.True(FrostWarning.Covered([At(Departure.AddMinutes(-15))], Departure));
        Assert.True(FrostWarning.Covered([At(Departure.AddHours(-2))], Departure));
        Assert.False(FrostWarning.Covered([At(Departure.AddHours(-3))], Departure));
        Assert.False(FrostWarning.Covered([At(Departure.AddMinutes(5))], Departure));
        Assert.False(FrostWarning.Covered([At(Departure.AddMinutes(-15), enabled: false)], Departure));
        Assert.False(FrostWarning.Covered([At(null)], Departure));
    }

    [Fact]
    public void TheDefrost_StartsTheUsualLeadBeforeLeaving() =>
        Assert.Equal(Departure.AddMinutes(-15), FrostWarning.DefrostStartUtc(Departure));
}
