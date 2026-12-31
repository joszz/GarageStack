using GarageStack.Core.Helpers;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

public class AuxBatteryTests
{
    private static readonly DateTime Start = new(2026, 12, 31, 20, 0, 0, DateTimeKind.Utc);

    // Polls at the given minutes, written oldest first and handed over newest first, the way the
    // repository returns them.
    private static double? Sustained(params (double Minutes, double? Volts)[] oldestFirst) =>
        AuxBattery.SustainedVoltage(oldestFirst.Select(p => new AuxBatteryReading(Start.AddMinutes(p.Minutes), p.Volts)).Reverse());

    [Fact]
    public void SustainedVoltage_LowOnEveryPoll_IsTheHighestOfThem() =>
        Assert.Equal(11.9, Sustained((0, 11.8), (2.5, 11.9), (5, 11.7)));

    [Fact]
    public void SustainedVoltage_OneDipAfterHigherPolls_IsNotTheDip() =>
        Assert.Equal(12.0, Sustained((0, 12.0), (2.5, 12.0), (5, 12.0), (7.5, 11.9)));

    // What it read before the last five minutes no longer counts, such as the 14 V of a drive.
    [Fact]
    public void SustainedVoltage_StopsAtTheFirstPollFiveMinutesBack() =>
        Assert.Equal(11.9, Sustained((0, 14.0), (2.5, 11.9), (5, 11.9), (7.5, 11.8)));

    // The gateway leaves a parked car alone for hours: the poll before the gap still counts.
    [Fact]
    public void SustainedVoltage_ReachesBackOverTheTimeTheCarSlept() =>
        Assert.Equal(12.1, Sustained((0, 12.1), (600, 11.9)));

    [Fact]
    public void SustainedVoltage_PollsThatDoNotReachBackFiveMinutes_IsUnknown()
    {
        Assert.Null(Sustained());
        Assert.Null(Sustained((0, 11.5)));
        Assert.Null(Sustained((0, 11.5), (2.5, 11.5)));
    }

    [Fact]
    public void SustainedVoltage_SkipsPollsWithoutAVoltage()
    {
        Assert.Equal(11.9, Sustained((0, 11.9), (2.5, null), (5, 11.8), (7.5, null)));
        Assert.Null(Sustained((0, null), (5, null)));
    }
}
