using GarageStack.Core.Helpers;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

public class AutoLockPolicyTests
{
    private static readonly DateTime ParkedAt = new(2026, 12, 11, 17, 0, 0, DateTimeKind.Utc);
    private const double CarLatitude = 52.0;
    private const double CarLongitude = 5.0;

    // About 0.0009 degrees of latitude per 100 m.
    private const double HundredMetresNorth = 0.0009;

    private static Vehicle Car(Action<AutoLockRule>? configure = null, bool enabled = true)
    {
        var rule = new AutoLockRule { Enabled = enabled };
        configure?.Invoke(rule);
        return new Vehicle
        {
            Vin = "FAKEVN00000000001",
            LastParkedAt = ParkedAt,
            ParkedLatitude = CarLatitude,
            ParkedLongitude = CarLongitude,
            AutoLock = rule,
        };
    }

    private static TelemetrySnapshot Unlocked(Action<TelemetrySnapshot>? configure = null)
    {
        var s = new TelemetrySnapshot { IsLocked = false, EngineRunning = false };
        configure?.Invoke(s);
        return s;
    }

    private static TelemetrySnapshot Locked() => new() { IsLocked = true, EngineRunning = false };

    // Polls at the given minutes after parking, handed over newest first as the repository does.
    private static List<StatusReading> Polls(params (double Minutes, TelemetrySnapshot State)[] oldestFirst) =>
        [.. oldestFirst.Select(p => new StatusReading(ParkedAt.AddMinutes(p.Minutes), p.State)).Reverse()];

    // The gateway's polls after parking, every two and a half minutes, all unlocked.
    private static List<StatusReading> UnlockedPolls(int count) =>
        Polls([.. Enumerable.Range(1, count).Select(i => (i * 2.5, Unlocked()))]);

    private static PhoneFix Fix(double minutes, double metresNorth, double? accuracy = 10, string tracker = "app:1") =>
        new(ParkedAt.AddMinutes(minutes), CarLatitude + metresNorth / 100 * HundredMetresNorth, CarLongitude,
            accuracy, null, tracker);

    private static AutoLockDecision Evaluate(
        Vehicle car, IReadOnlyList<StatusReading> polls, double nowMinutes, IReadOnlyList<PhoneFix>? fixes = null,
        bool? engineRunning = false) =>
        AutoLockPolicy.Evaluate(car, engineRunning, polls, fixes ?? [], ParkedAt.AddMinutes(nowMinutes));

    [Fact]
    public void SwitchedOff_IsOff()
    {
        Assert.Equal(AutoLockState.Off, Evaluate(Car(enabled: false), UnlockedPolls(4), 11).State);
    }

    [Fact]
    public void NeverSetUp_IsOff()
    {
        var car = Car();
        car.AutoLock = null;
        Assert.Equal(AutoLockState.Off, Evaluate(car, UnlockedPolls(4), 11).State);
    }

    [Fact]
    public void EngineRunning_IsOff()
    {
        Assert.Equal(AutoLockState.Off, Evaluate(Car(), UnlockedPolls(4), 11, engineRunning: true).State);
    }

    [Fact]
    public void AlreadyLockedForThisParking_IsHandled()
    {
        var car = Car(r => r.HandledParkedAt = ParkedAt);
        Assert.Equal(AutoLockState.Handled, Evaluate(car, UnlockedPolls(4), 11).State);
    }

    [Fact]
    public void UnlockedForFiveMinutesOfPolls_IsDue_ByThePolls()
    {
        var decision = Evaluate(Car(), UnlockedPolls(3), 8);

        Assert.Equal(AutoLockState.Due, decision.State);
        Assert.Equal(AutoLockTrigger.Polls, decision.Trigger);
    }

    [Fact]
    public void OneUnlockedPoll_IsWaiting()
    {
        Assert.Equal(AutoLockState.Waiting, Evaluate(Car(), UnlockedPolls(1), 3).State);
    }

    // Unlocked while driving and just after: the five minutes may not start before the car stopped,
    // or it would lock with the driver still in the seat.
    [Fact]
    public void PollsFromTheDrive_DoNotCount()
    {
        var polls = Polls((-6, Unlocked()), (-3, Unlocked()), (1, Unlocked()));
        Assert.Equal(AutoLockState.Waiting, Evaluate(Car(), polls, 2).State);
    }

    [Fact]
    public void NoPollSinceParking_IsWaiting()
    {
        Assert.Equal(AutoLockState.Waiting, Evaluate(Car(), Polls((-1, Unlocked())), 1).State);
    }

    [Fact]
    public void NewestPollLocked_IsLocked()
    {
        var polls = Polls((2.5, Unlocked()), (5, Unlocked()), (7.5, Locked()));
        Assert.Equal(AutoLockState.Locked, Evaluate(Car(), polls, 8).State);
    }

    [Theory]
    [InlineData("driver")]
    [InlineData("boot")]
    [InlineData("bonnet")]
    public void SomethingOpen_IsBlocked(string opening)
    {
        var open = Unlocked(s =>
        {
            s.DriverDoorOpen = opening == "driver";
            s.TrunkOpen = opening == "boot";
            s.BonnetOpen = opening == "bonnet";
        });
        var polls = Polls((2.5, Unlocked()), (5, Unlocked()), (7.5, open));

        Assert.Equal(AutoLockState.Blocked, Evaluate(Car(), polls, 8).State);
    }

    [Fact]
    public void BeforeTheDelay_IsWaiting_AndDueOnceItPassed()
    {
        var car = Car(r => r.DelayMinutes = 15);
        var polls = UnlockedPolls(4);

        Assert.Equal(AutoLockState.Waiting, Evaluate(car, polls, 11).State);
        Assert.Equal(AutoLockState.Due, Evaluate(car, polls, 15).State);
    }

    [Fact]
    public void PhoneNearThenFar_IsDue_ByThePhone_BeforeThePollsWould()
    {
        var car = Car(r => r.UsePhone = true);
        var fixes = new[] { Fix(0.5, 5), Fix(3, 400) };

        var decision = Evaluate(car, UnlockedPolls(1), 4, fixes);

        Assert.Equal(AutoLockState.Due, decision.State);
        Assert.Equal(AutoLockTrigger.Phone, decision.Trigger);
    }

    [Fact]
    public void PhoneWalkedAway_ButPhoneNotUsed_IsWaiting()
    {
        var fixes = new[] { Fix(0.5, 5), Fix(3, 400) };
        Assert.Equal(AutoLockState.Waiting, Evaluate(Car(), UnlockedPolls(1), 4, fixes).State);
    }

    // A phone that was never at the car is someone else's: still at home while the car is out.
    [Fact]
    public void PhoneOnlyEverFar_IsWaiting()
    {
        var car = Car(r => r.UsePhone = true);
        Assert.Equal(AutoLockState.Waiting, Evaluate(car, UnlockedPolls(1), 4, [Fix(1, 5000), Fix(3, 5000)]).State);
    }

    [Fact]
    public void TwoPhones_OneAtTheCarOneFar_Holds()
    {
        var car = Car(r => r.UsePhone = true);
        var fixes = new[] { Fix(0.5, 5, tracker: "dawarich-a"), Fix(3, 5000, tracker: "dawarich-b") };

        Assert.Equal(AutoLockState.HeldByPhone, Evaluate(car, UnlockedPolls(1), 4, fixes).State);
    }

    [Fact]
    public void PhoneWalkedOffAndCameBack_Holds()
    {
        var car = Car(r => r.UsePhone = true);
        var fixes = new[] { Fix(0.5, 5), Fix(2, 400), Fix(3.5, 20) };

        Assert.Equal(AutoLockState.HeldByPhone, Evaluate(car, UnlockedPolls(1), 4, fixes).State);
    }

    // Back within the walk-away distance but not at the car: not gone, not held either.
    [Fact]
    public void PhoneWalkedOffAndCameNear_IsWaiting()
    {
        var car = Car(r => r.UsePhone = true);
        var fixes = new[] { Fix(0.5, 5), Fix(2, 400), Fix(3.5, 80) };

        Assert.Equal(AutoLockState.Waiting, Evaluate(car, UnlockedPolls(1), 4, fixes).State);
    }

    [Fact]
    public void PhoneFarFixTooOld_IsWaiting()
    {
        var car = Car(r => r.UsePhone = true);
        var fixes = new[] { Fix(0.5, 5), Fix(1, 400) };

        Assert.Equal(AutoLockState.Waiting, Evaluate(car, UnlockedPolls(1), 4.5, fixes).State);
    }

    // 180 m out, give or take 90: it may still be within the 150 m.
    [Fact]
    public void PhoneFarButVague_IsWaiting()
    {
        var car = Car(r => r.UsePhone = true);
        var fixes = new[] { Fix(0.5, 5), Fix(3, 180, accuracy: 90) };

        Assert.Equal(AutoLockState.Waiting, Evaluate(car, UnlockedPolls(1), 4, fixes).State);
    }

    [Fact]
    public void PhoneAfterItsWindow_IsWaiting()
    {
        var car = Car(r => r.UsePhone = true);
        var minutes = AutoLockPolicy.PhoneWindow.TotalMinutes + 5;
        var polls = Polls((minutes - 1, Unlocked()));
        var fixes = new[] { Fix(0.5, 5), Fix(minutes - 1, 400) };

        Assert.Equal(AutoLockState.Waiting, Evaluate(car, polls, minutes, fixes).State);
    }

    // The driver sits in the parked car with the engine off: the polls alone would lock them in.
    [Fact]
    public void PhoneAtTheCar_HoldsThePollsLock()
    {
        var car = Car(r => r.UsePhone = true);
        var fixes = new[] { Fix(0.5, 5), Fix(6, 10) };

        Assert.Equal(AutoLockState.HeldByPhone, Evaluate(car, UnlockedPolls(3), 8, fixes).State);
    }

    // A phone that keeps still sends little: its last fix, from the drive, still holds.
    [Fact]
    public void QuietPhoneLastSeenAtTheCar_Holds()
    {
        var car = Car(r => r.UsePhone = true);
        Assert.Equal(AutoLockState.HeldByPhone, Evaluate(car, UnlockedPolls(3), 8, [Fix(-1, 3, tracker: "dawarich-phone")]).State);
    }

    // A phone that went quiet at the car and stayed so may have left without a word.
    [Fact]
    public void PhoneQuietPastTheHold_IsDue_ByThePolls()
    {
        var car = Car(r => r.UsePhone = true);
        var now = 0.5 + AutoLockPolicy.PhoneHoldMaxAge.TotalMinutes + 1;

        var decision = Evaluate(car, UnlockedPolls(3), now, [Fix(0.5, 5, tracker: "dawarich-phone")]);

        Assert.Equal(AutoLockState.Due, decision.State);
        Assert.Equal(AutoLockTrigger.Polls, decision.Trigger);
    }

    // The app on screen sends a fix a minute even standing still: quiet, it was closed.
    [Fact]
    public void AppQuietPastItsShorterHold_IsDue_ByThePolls()
    {
        var car = Car(r => r.UsePhone = true);
        var now = 2 + AutoLockPolicy.AppHoldMaxAge.TotalMinutes + 1;

        var decision = Evaluate(car, UnlockedPolls(3), now, [Fix(2, 5, tracker: "app:1")]);

        Assert.Equal(AutoLockState.Due, decision.State);
        Assert.Equal(AutoLockTrigger.Polls, decision.Trigger);
    }

    [Fact]
    public void AppStillSending_Holds()
    {
        var car = Car(r => r.UsePhone = true);
        var fixes = new[] { Fix(5, 5, tracker: "app:1"), Fix(6, 6, tracker: "app:1"), Fix(7, 5, tracker: "app:1") };

        Assert.Equal(AutoLockState.HeldByPhone, Evaluate(car, UnlockedPolls(3), 8, fixes).State);
    }

    // Parked at home, the phone in the house beside it: near, but not at the car.
    [Fact]
    public void PhoneNearButNotAtTheCar_IsDue_ByThePolls()
    {
        var car = Car(r => r.UsePhone = true);
        var decision = Evaluate(car, UnlockedPolls(3), 8, [Fix(0.5, 5), Fix(6, 60)]);

        Assert.Equal(AutoLockState.Due, decision.State);
        Assert.Equal(AutoLockTrigger.Polls, decision.Trigger);
    }

    [Fact]
    public void PhoneAtTheCar_ButPhoneNotUsed_IsDue()
    {
        Assert.Equal(AutoLockState.Due, Evaluate(Car(), UnlockedPolls(3), 8, [Fix(6, 10)]).State);
    }

    // The driver still in the seat while a passenger walks off.
    [Fact]
    public void OnePhoneAtTheCar_OneWalkedAway_Holds()
    {
        var car = Car(r => r.UsePhone = true);
        var fixes = new[]
        {
            Fix(0.5, 5, tracker: "app:1"), Fix(3, 10, tracker: "app:1"),
            Fix(0.5, 5, tracker: "dawarich-phone"), Fix(3, 400, tracker: "dawarich-phone"),
        };

        Assert.Equal(AutoLockState.HeldByPhone, Evaluate(car, UnlockedPolls(1), 4, fixes).State);
    }

    [Fact]
    public void PhoneAtTheCar_AfterItsWindow_IsDue()
    {
        var car = Car(r => r.UsePhone = true);
        var minutes = AutoLockPolicy.PhoneWindow.TotalMinutes + 5;

        Assert.Equal(AutoLockState.Due, Evaluate(car, UnlockedPolls(4), minutes, [Fix(minutes - 2, 5)]).State);
    }

    [Fact]
    public void WantsPhone_WhileWaitingOrDue_WithThePhoneOn_AndInItsWindow()
    {
        var car = Car(r => r.UsePhone = true);
        var waiting = new AutoLockDecision(AutoLockState.Waiting);

        Assert.True(AutoLockPolicy.WantsPhone(car, waiting, ParkedAt.AddMinutes(4)));
        Assert.True(AutoLockPolicy.WantsPhone(car, new AutoLockDecision(AutoLockState.Due, AutoLockTrigger.Polls), ParkedAt.AddMinutes(8)));
        Assert.False(AutoLockPolicy.WantsPhone(car, new AutoLockDecision(AutoLockState.Locked), ParkedAt.AddMinutes(4)));
        Assert.False(AutoLockPolicy.WantsPhone(car, waiting, ParkedAt + AutoLockPolicy.PhoneWindow + TimeSpan.FromMinutes(1)));
        Assert.False(AutoLockPolicy.WantsPhone(Car(), waiting, ParkedAt.AddMinutes(4)));
    }

    [Fact]
    public void HoldsUnlockedAlert_WhileALockIsToCome()
    {
        Assert.True(AutoLockPolicy.HoldsUnlockedAlert(Car(), UnlockedPolls(4)));
        Assert.False(AutoLockPolicy.HoldsUnlockedAlert(Car(enabled: false), UnlockedPolls(4)));
    }

    // The car will not lock with a door open, so the user hears of it at once.
    [Fact]
    public void HoldsUnlockedAlert_NotWithADoorOpen()
    {
        var polls = Polls((2.5, Unlocked(s => s.RearLeftDoorOpen = true)));
        Assert.False(AutoLockPolicy.HoldsUnlockedAlert(Car(), polls));
    }

    // The gateway may not poll after the lock, leaving its last poll unlocked.
    [Fact]
    public void HoldsUnlockedAlert_AfterTheLock_OnPollsFromBeforeIt()
    {
        var car = Car(r =>
        {
            r.HandledParkedAt = ParkedAt;
            r.LastRunAt = ParkedAt.AddMinutes(8);
            r.LastOutcome = AutoLockOutcome.Locked;
        });

        Assert.True(AutoLockPolicy.HoldsUnlockedAlert(car, UnlockedPolls(3)));
        Assert.False(AutoLockPolicy.HoldsUnlockedAlert(car, Polls((2.5, Unlocked()), (30, Unlocked()))));
    }

    // A lock that failed sent the alert itself, with the button to try again.
    [Fact]
    public void HoldsUnlockedAlert_NotAfterAFailedLock()
    {
        var car = Car(r =>
        {
            r.HandledParkedAt = ParkedAt;
            r.LastRunAt = ParkedAt.AddMinutes(8);
            r.LastOutcome = AutoLockOutcome.Failed;
        });

        Assert.False(AutoLockPolicy.HoldsUnlockedAlert(car, UnlockedPolls(3)));
    }
}
