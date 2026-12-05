using GarageStack.Core.Helpers;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

public class ClimateRunPlannerTests
{
    private static readonly DateTime Start = new(2026, 11, 29, 6, 0, 0, DateTimeKind.Utc);

    private static ClimateRun Run(int minutes = 30) => new()
    {
        Mode = ClimateScheduleMode.On,
        StartedAt = Start,
        CycleStartedAt = Start,
        Until = Start.AddMinutes(minutes),
    };

    private static ClimateRunDecision At(ClimateRun run, TimeSpan sinceStart, ClimateRunObservation? seen = null) =>
        ClimateRunPlanner.Next(run, Start + sinceStart, seen ?? ClimateRunObservation.Nothing);

    [Fact]
    public void WithinTheCycle_Waits()
    {
        Assert.Equal(ClimateRunDecision.Wait, At(Run(), TimeSpan.FromMinutes(5)));
    }

    [Fact]
    public void JustAfterTheCycleRunsOut_StillWaits_ForTheCarToHaveSwitchedItOff()
    {
        Assert.Equal(ClimateRunDecision.Wait, At(Run(), TimeSpan.FromMinutes(10) + TimeSpan.FromSeconds(14)));
    }

    [Fact]
    public void OnceTheMarginHasPassed_Restarts()
    {
        Assert.Equal(ClimateRunDecision.Restart, At(Run(), TimeSpan.FromMinutes(10) + ClimateRunLimits.RestartMargin));
    }

    [Fact]
    public void ARestartedCycle_CountsFromItsOwnStart()
    {
        var run = Run();
        run.CycleStartedAt = Start.AddMinutes(10).AddSeconds(40);

        Assert.Equal(ClimateRunDecision.Wait, At(run, TimeSpan.FromMinutes(20)));
        Assert.Equal(ClimateRunDecision.Restart, At(run, TimeSpan.FromMinutes(21)));
    }

    [Fact]
    public void LessThanAMinuteLeft_StartsNoNewCycle()
    {
        var run = Run(20);
        run.CycleStartedAt = Start.AddMinutes(9).AddSeconds(30);
        run.EndingNotifiedAt = Start.AddMinutes(18);

        // The cycle ran out at 19:30 and the restart was due at 19:45, with 15 s of the run left.
        Assert.Equal(ClimateRunDecision.Wait, At(run, TimeSpan.FromMinutes(19) + TimeSpan.FromSeconds(45)));
    }

    [Fact]
    public void AtItsEnd_Finishes()
    {
        Assert.Equal(ClimateRunDecision.End(ClimateRunEnd.Finished), At(Run(10), TimeSpan.FromMinutes(10)));
    }

    [Fact]
    public void ACarThatMoved_EndsAsDriven_EvenBeforeItsTime()
    {
        var decision = At(Run(), TimeSpan.FromMinutes(3), new ClimateRunObservation(true, true, Start.AddMinutes(2)));

        Assert.Equal(ClimateRunDecision.End(ClimateRunEnd.Driven), decision);
    }

    [Fact]
    public void ClimateReportedOffWellBeforeTheCycleRunsOut_EndsAsSwitchedOff()
    {
        var decision = At(Run(), TimeSpan.FromMinutes(6), new ClimateRunObservation(false, false, Start.AddMinutes(5)));

        Assert.Equal(ClimateRunDecision.End(ClimateRunEnd.SwitchedOff), decision);
    }

    [Fact]
    public void ClimateReportedOffRightAfterTheStart_IsTheReadingFromBefore_AndWaits()
    {
        var seen = new ClimateRunObservation(false, false, Start.AddSeconds(30));

        Assert.Equal(ClimateRunDecision.Wait, At(Run(), TimeSpan.FromMinutes(2), seen));
    }

    [Fact]
    public void ClimateReportedOffAsTheCycleRunsOut_IsTheCarsOwnTimer_AndRestarts()
    {
        var seen = new ClimateRunObservation(false, false, Start.AddMinutes(9).AddSeconds(30));

        Assert.Equal(ClimateRunDecision.Restart, At(Run(), TimeSpan.FromMinutes(11), seen));
    }

    [Fact]
    public void TwoMinutesBeforeTheLastCycleRunsOut_TellsTheUser()
    {
        Assert.Equal(ClimateRunDecision.Wait, At(Run(10), TimeSpan.FromMinutes(7) + TimeSpan.FromSeconds(59)));
        Assert.Equal(ClimateRunDecision.NotifyEnding, At(Run(10), TimeSpan.FromMinutes(8)));
    }

    [Fact]
    public void BeforeACycleThatIsStartedAgain_TellsNothing()
    {
        Assert.Equal(ClimateRunDecision.Wait, At(Run(20), TimeSpan.FromMinutes(9)));
    }

    [Fact]
    public void TheLastCycleOfALongerRun_IsAnnounced()
    {
        var run = Run(20);
        run.CycleStartedAt = Start.AddMinutes(10).AddSeconds(20);

        Assert.Equal(ClimateRunDecision.NotifyEnding, At(run, TimeSpan.FromMinutes(18) + TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void AnEndAlreadyAnnounced_IsNotAnnouncedAgain()
    {
        var run = Run(10);
        run.EndingNotifiedAt = Start.AddMinutes(8);

        Assert.Equal(ClimateRunDecision.Wait, At(run, TimeSpan.FromMinutes(9)));
    }

    [Fact]
    public void AnEndedRun_HasNothingToDo()
    {
        var run = Run();
        run.EndedAt = Start.AddMinutes(1);
        run.EndReason = ClimateRunEnd.Stopped;

        Assert.Equal(ClimateRunDecision.Wait, At(run, TimeSpan.FromMinutes(11)));
    }

    [Fact]
    public void Extending_AddsAStepToTheEnd()
    {
        var run = Run(20);

        Assert.Equal(Start.AddMinutes(30), ClimateRunPlanner.ExtendedUntil(run, Start.AddMinutes(5)));
    }

    [Fact]
    public void Extending_NeverGoesPastTheLongestRunFromNow()
    {
        var run = Run(40);

        Assert.Equal(Start.AddMinutes(41), ClimateRunPlanner.ExtendedUntil(run, Start.AddMinutes(1)));
    }

    [Fact]
    public void ExtendingARunThatIsOver_CountsFromNow()
    {
        var run = Run(10);

        Assert.Equal(Start.AddMinutes(22), ClimateRunPlanner.ExtendedUntil(run, Start.AddMinutes(12)));
    }

    [Theory]
    [InlineData(10, true)]
    [InlineData(40, true)]
    [InlineData(30, true)]
    [InlineData(0, false)]
    [InlineData(15, false)]
    [InlineData(50, false)]
    public void ValidMinutes_AreWholeCyclesUpToForty(double minutes, bool valid)
    {
        Assert.Equal(valid, ClimateRunLimits.IsValidMinutes(minutes));
    }
}
