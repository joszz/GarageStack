using GarageStack.Core.Models;

namespace GarageStack.Tests;

public class ChargingReportTests
{
    private static readonly DateTime T0 = new(2026, 12, 28, 20, 0, 0, DateTimeKind.Utc);

    private static ChargingReport Stop(DateTime recordedAt, DateTime? vehicleStateAt = null) => new(recordedAt, vehicleStateAt, null);

    [Fact]
    public void StopWithItsOwnChargeData_IsTheCarsWord() =>
        Assert.False(Stop(T0, T0.AddSeconds(1)).IsAssumedStop(T0.AddSeconds(4)));

    [Fact]
    public void StopAfterPollsWithoutChargeData_IsAssumed() =>
        Assert.True(Stop(T0, T0.AddSeconds(1)).IsAssumedStop(T0.AddMinutes(-15)));

    // The charge request can fail so slowly that the stop lands in a row after the vehicle poll's.
    [Fact]
    public void AssumedStopInARowOfItsOwn_IsAssumed() =>
        Assert.True(Stop(T0).IsAssumedStop(T0.AddMinutes(-15)));

    // On a reconnect the broker sends everything again: a new row, with the stamps of the old poll.
    [Fact]
    public void RealStopDeliveredAgainLater_IsStillTheCarsWord() =>
        Assert.False(Stop(T0, T0.AddHours(-3)).IsAssumedStop(T0.AddHours(-3).AddSeconds(3)));

    [Fact]
    public void ClocksALittleApart_DoNotMakeAStopAssumed() =>
        Assert.False(Stop(T0).IsAssumedStop(T0.AddSeconds(-20)));

    [Fact]
    public void NoChargeStampAtAll_IsTakenAsItIs() =>
        Assert.False(Stop(T0, T0).IsAssumedStop(null));
}
