using GarageStack.Core.Helpers;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

public class TemperatureCurveTests
{
    private static readonly DateTime Noon = new(2026, 10, 11, 12, 0, 0, DateTimeKind.Utc);

    private static TemperatureReading Reading(double minutes, double? inside, double? outside, bool? engine = false) =>
        new(Noon.AddMinutes(minutes), inside, outside, engine);

    [Fact]
    public void EveryHalfHourHasAPoint_WithTheMeanOfItsReadings()
    {
        var points = TemperatureCurve.Build(
            [Reading(0, 20, 10), Reading(29.9, 21, 11), Reading(60, 18, null)], Noon, Noon.AddMinutes(61));

        Assert.Equal(
            [
                new TemperaturePoint(Noon, 20.5, 10.5),
                new TemperaturePoint(Noon.AddMinutes(30), null, null),
                new TemperaturePoint(Noon.AddMinutes(60), 18, null),
            ],
            points);
    }

    [Fact]
    public void APeriodStartsWithTheWholeHalfHourItFallsIn_AndEndsBeforeItsEnd()
    {
        var points = TemperatureCurve.Build(
            [Reading(-1, 5, 5), Reading(2, 20, 10), Reading(30, 30, 30)], Noon.AddMinutes(10), Noon.AddMinutes(30));

        Assert.Equal([new TemperaturePoint(Noon, 20, 10)], points);
    }

    // The reading from before the period is not in it, but says whether to believe the parked 0.
    [Theory]
    [InlineData(22, null)]
    [InlineData(4, 0.0)]
    public void AParkedZero_CountsOnlyAfterACold(double before, double? expected)
    {
        var points = TemperatureCurve.Build([Reading(-300, 22, before), Reading(5, 19, 0)], Noon, Noon.AddMinutes(30));

        Assert.Equal([new TemperaturePoint(Noon, 19, expected)], points);
    }

    [Fact]
    public void AZeroOnTheRoadIsMeasured()
    {
        var points = TemperatureCurve.Build([Reading(-300, 22, 18), Reading(5, 19, 0, engine: true)], Noon, Noon.AddMinutes(30));

        Assert.Equal(0, Assert.Single(points).ExteriorTemperature);
    }
}
