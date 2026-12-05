using GarageStack.Api.Endpoints;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

public class ClimateRunEndpointsTests
{
    private static readonly DateTime Start = new(2026, 11, 29, 6, 0, 0, DateTimeKind.Utc);

    private static ClimateRun Run(int minutes = 20) => new()
    {
        Mode = ClimateScheduleMode.On,
        StartedAt = Start,
        CycleStartedAt = Start,
        Until = Start.AddMinutes(minutes),
    };

    [Fact]
    public void Extend_AddsAStep_ToARunGoingOn()
    {
        var run = Run();

        Assert.True(ClimateRunEndpoints.Extend(run, Start.AddMinutes(5)));
        Assert.Equal(Start.AddMinutes(30), run.Until);
    }

    [Fact]
    public void Extend_HasTheNewEndAnnouncedAgain()
    {
        var run = Run(10);
        run.EndingNotifiedAt = Start.AddMinutes(8);

        Assert.True(ClimateRunEndpoints.Extend(run, Start.AddMinutes(9)));
        Assert.Null(run.EndingNotifiedAt);
    }

    [Fact]
    public void Extend_TakesUpARunThatJustFinished_SoTheWorkerStartsClimateAgain()
    {
        var run = Run(10);
        run.EndedAt = Start.AddMinutes(10);
        run.EndReason = ClimateRunEnd.Finished;

        Assert.True(ClimateRunEndpoints.Extend(run, Start.AddMinutes(12)));
        Assert.True(run.IsActive);
        Assert.Null(run.EndReason);
        Assert.Equal(Start.AddMinutes(22), run.Until);
    }

    [Theory]
    [InlineData(ClimateRunEnd.Finished, 21)]
    [InlineData(ClimateRunEnd.Stopped, 11)]
    [InlineData(ClimateRunEnd.RestartFailed, 11)]
    public void Extend_LeavesARunThatEndedOtherwiseOrLongAgo(ClimateRunEnd reason, int minutesAfterStart)
    {
        var run = Run(10);
        run.EndedAt = Start.AddMinutes(10);
        run.EndReason = reason;

        Assert.False(ClimateRunEndpoints.Extend(run, Start.AddMinutes(minutesAfterStart)));
        Assert.False(run.IsActive);
    }

    [Fact]
    public void ToDto_NamesTheNextRestart_OnlyWhenTheRunLastsThatLong()
    {
        Assert.Equal(Start.AddMinutes(10).AddSeconds(15), ClimateRunEndpoints.ToDto(Run(20)).NextRestartAt);
        Assert.Null(ClimateRunEndpoints.ToDto(Run(10)).NextRestartAt);
    }

    [Fact]
    public void ToDto_OfAnEndedRun_SaysWhy_AndNamesNoRestart()
    {
        var run = Run();
        run.EndedAt = Start.AddMinutes(11);
        run.EndReason = ClimateRunEnd.RestartFailed;
        run.EndDetail = "refused";

        var dto = ClimateRunEndpoints.ToDto(run);

        Assert.False(dto.Active);
        Assert.Null(dto.NextRestartAt);
        Assert.Equal(ClimateRunEnd.RestartFailed, dto.EndReason);
        Assert.Equal("refused", dto.EndDetail);
        Assert.Equal(DateTimeKind.Utc, dto.Until.Kind);
    }
}
