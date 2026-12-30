using GarageStack.Core.Helpers;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace GarageStack.Tests;

public class DailyCounterTotalTests
{
    // The same cases as the frontend's dailyCounterTotal, which this replaces for the statistics page.
    [Theory]
    [InlineData(new double[] { }, false, null)]
    [InlineData(new double[] { }, true, null)]
    [InlineData(new[] { 2.1, 9.8, 16.3, 16.3 }, false, 16.3)]
    // 21.4 kWh carried over from yesterday, reset after midnight, then driving resumed.
    [InlineData(new[] { 21.4, 0, 1.2, 4.5 }, true, 4.5)]
    // 0.03 is above 5 % of the 0.5 peak, so only the noise floor flags it as a reset.
    [InlineData(new[] { 0.5, 0.03, 0.8 }, true, 0.8)]
    [InlineData(new[] { 18.7, 0 }, true, null)]
    [InlineData(new[] { 10, 12.5, 14 }, true, 4.0)]
    [InlineData(new[] { 7.3, 7.3 }, true, null)]
    // Hundredths of a litre: yesterday's 907.7 carried over, reset, then 394 burned today.
    [InlineData(new[] { 907.7, 0, 106.6, 394 }, true, 394.0)]
    [InlineData(new[] { 106.6, 394 }, false, 394.0)]
    // An MG4 charged at 08:20 and 18:05 on the way (kWh): its counter starts again at each charge.
    [InlineData(new[] { 0.0, 12.31, 0.63, 40.87, 0, 5.14 }, false, 58.32)]
    [InlineData(new[] { 0.0, 12.31, 0.63, 40.87, 0, 5.14 }, true, 58.32)]
    // The first poll after the charge found the car driving again.
    [InlineData(new[] { 2.0, 9.14, 3.45, 13.58 }, false, 22.72)]
    // Regeneration takes a little back: no reset.
    [InlineData(new[] { 4.2, 6.1, 5.8, 7.3 }, false, 7.3)]
    public void CounterTotal_ReadsADaysCounterLikeThePageDid(double[] readings, bool isPartialDay, double? expected)
    {
        Assert.Equal(expected, DailyStatsBuilder.CounterTotal(readings, isPartialDay));
    }
}

public class DailyStatsBuilderTests
{
    private static readonly TimeZoneInfo Amsterdam = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");
    private static readonly DateOnly Today = new(2026, 10, 12);

    private static TelemetryHistoryPoint Reading(
        DateTime utc, double? soc = null, double? volts = null, double? counter = null, double? distance = null,
        double? outside = null, double? odometer = null, bool? engine = false, double? inside = null) =>
        new(utc, null, soc, counter, volts, null, null, null, null, null, null, distance, null, null, null, null, outside,
            odometer, engine, InteriorTemperature: inside);

    [Fact]
    public void AReadingBelongsToItsLocalDay()
    {
        var builder = new DailyStatsBuilder(Amsterdam, new DateOnly(2026, 10, 10), new DateOnly(2026, 10, 11), Today);

        // 22:30 UTC on the 10th is 00:30 on the 11th in Amsterdam (summer time, UTC+2).
        builder.Add(Reading(new DateTime(2026, 10, 10, 21, 30, 0, DateTimeKind.Utc), soc: 40));
        builder.Add(Reading(new DateTime(2026, 10, 10, 22, 30, 0, DateTimeKind.Utc), soc: 80));

        var stats = builder.Build();
        Assert.Equal([40.0, 80.0], stats.Select(s => s.EvSocPercent));
    }

    [Fact]
    public void ADayAveragesEveryReadingOfIt()
    {
        var builder = new DailyStatsBuilder(Amsterdam, Today.AddDays(-1), Today.AddDays(-1), Today);
        var morning = new DateTime(2026, 10, 11, 6, 0, 0, DateTimeKind.Utc);

        builder.Add(Reading(morning, soc: 50));
        builder.Add(Reading(morning.AddHours(1), soc: 60));
        builder.Add(Reading(morning.AddHours(2), soc: 70));

        var day = Assert.Single(builder.Build());
        Assert.Equal(60, day.EvSocPercent);
        Assert.Null(day.FuelLevelPercent);
    }

    // The 12 V battery's health is where it rests parked: driving, the DC-DC converter holds it
    // near 14 V whatever state it is in, so a day's average says how much the car drove.
    [Fact]
    public void ADaysTwelveVoltIsItsLowestReadingWithTheEngineOff()
    {
        var builder = new DailyStatsBuilder(Amsterdam, Today.AddDays(-1), Today.AddDays(-1), Today);
        var morning = new DateTime(2026, 10, 11, 4, 0, 0, DateTimeKind.Utc);

        builder.Add(Reading(morning, volts: 12.2));
        builder.Add(Reading(morning.AddHours(2), volts: 11.8, engine: true));
        builder.Add(Reading(morning.AddHours(3), volts: 14.0, engine: true));
        builder.Add(Reading(morning.AddHours(8), volts: 12.0));
        builder.Add(Reading(morning.AddHours(9), volts: 12.9, engine: null));

        Assert.Equal(12.0, Assert.Single(builder.Build()).BatteryVoltageLow);
    }

    [Fact]
    public void ADayDrivenWithoutAParkedReadingHasNoTwelveVolt()
    {
        var builder = new DailyStatsBuilder(Amsterdam, Today.AddDays(-1), Today.AddDays(-1), Today);

        builder.Add(Reading(new DateTime(2026, 10, 11, 7, 0, 0, DateTimeKind.Utc), volts: 14.0, engine: true));

        Assert.Null(Assert.Single(builder.Build()).BatteryVoltageLow);
    }

    [Fact]
    public void ADayAveragesItsOutsideTemperature()
    {
        var builder = new DailyStatsBuilder(Amsterdam, Today.AddDays(-1), Today.AddDays(-1), Today);
        var morning = new DateTime(2026, 10, 11, 6, 0, 0, DateTimeKind.Utc);

        builder.Add(Reading(morning, volts: 12.4, outside: 4));
        builder.Add(Reading(morning.AddHours(6), volts: 12.5, outside: 11));
        builder.Add(Reading(morning.AddHours(12), volts: 12.5));

        Assert.Equal(7.5, Assert.Single(builder.Build()).ExteriorTemperature);
    }

    // The 0 a warm parked car sends unmeasured is not the coldest it got.
    [Fact]
    public void ADayHasItsColdestAndWarmestOutside_AndItsWarmestInside()
    {
        var builder = new DailyStatsBuilder(Amsterdam, Today.AddDays(-2), Today.AddDays(-1), Today);
        var morning = new DateTime(2026, 10, 11, 6, 0, 0, DateTimeKind.Utc);

        builder.Add(Reading(morning, outside: 13, inside: 11));
        builder.Add(Reading(morning.AddHours(1), outside: 12, inside: 22, engine: true));
        builder.Add(Reading(morning.AddHours(6), outside: 0, inside: 19));
        builder.Add(Reading(morning.AddHours(7), outside: 17, inside: 27));

        var stats = builder.Build();
        Assert.Equal((null, null, null), (stats[0].ExteriorTemperatureLow, stats[0].ExteriorTemperatureHigh, stats[0].InteriorTemperatureHigh));
        Assert.Equal((12, 17, 27), (stats[1].ExteriorTemperatureLow, stats[1].ExteriorTemperatureHigh, stats[1].InteriorTemperatureHigh));
    }

    // An MG4 EV Urban sends 0 in many of its parked polls without having measured anything.
    [Fact]
    public void AParkedZeroOnAWarmDay_IsNotAReading()
    {
        var builder = new DailyStatsBuilder(Amsterdam, Today.AddDays(-1), Today.AddDays(-1), Today);
        var morning = new DateTime(2026, 10, 11, 6, 0, 0, DateTimeKind.Utc);

        builder.Add(Reading(morning, outside: 0));
        builder.Add(Reading(morning.AddHours(1), outside: 20, engine: true));
        builder.Add(Reading(morning.AddHours(2), outside: 0));
        builder.Add(Reading(morning.AddHours(3), outside: 0, engine: null));
        builder.Add(Reading(morning.AddHours(4), outside: 24));

        Assert.Equal(22, Assert.Single(builder.Build()).ExteriorTemperature);
    }

    [Theory]
    [InlineData(3, false, 1.0)] // Parked in the cold: 3, 0 and 0.
    [InlineData(18, true, 6.0)] // Driven out of a warm garage into the frost, then parked: 18, 0 and 0.
    public void ARealZeroCounts(double before, bool engine, double mean)
    {
        var builder = new DailyStatsBuilder(Amsterdam, Today.AddDays(-1), Today.AddDays(-1), Today);
        var morning = new DateTime(2026, 10, 11, 6, 0, 0, DateTimeKind.Utc);

        builder.Add(Reading(morning, outside: before));
        builder.Add(Reading(morning.AddHours(1), outside: 0, engine: engine));
        builder.Add(Reading(morning.AddHours(2), outside: 0));

        Assert.Equal(mean, Assert.Single(builder.Build()).ExteriorTemperature);
    }

    // The day read alone has to know the reading before it, or its zeros would come out otherwise than
    // in a longer span.
    [Theory]
    [InlineData(4, 0.0)]
    [InlineData(20, null)]
    public async Task AParkedZeroIsCheckedAgainstTheDayBefore(double dayBefore, double? expected)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = new DateTime(2026, 10, 10, 12, 0, 0, DateTimeKind.Utc), ExteriorTemperature = dayBefore, EngineRunning = false, BatteryVoltage = 12.4 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = new DateTime(2026, 10, 10, 18, 0, 0, DateTimeKind.Utc), ExteriorTemperature = 0, EngineRunning = false, BatteryVoltage = 12.4 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = new DateTime(2026, 10, 11, 12, 0, 0, DateTimeKind.Utc), ExteriorTemperature = 0, EngineRunning = false, BatteryVoltage = 12.4 });
        await db.SaveChangesAsync(ct);
        var repo = new TelemetryRepository(db);
        var day = Today.AddDays(-1);

        var alone = await repo.GetDailyStatsAsync(vehicle.Id, day, day, Amsterdam, Today, ct);
        var inSpan = await repo.GetDailyStatsAsync(vehicle.Id, day.AddDays(-1), day, Amsterdam, Today, ct);

        Assert.Equal(expected, Assert.Single(alone).ExteriorTemperature);
        Assert.Equal(expected, inSpan[^1].ExteriorTemperature);
    }

    // Every day of the period comes back, so a chart's axis spans it evenly; the future does not.
    [Fact]
    public void EveryDayUpToTodayComesBack_EvenWithoutReadings()
    {
        var builder = new DailyStatsBuilder(Amsterdam, Today.AddDays(-2), Today.AddDays(5), Today);

        var stats = builder.Build();

        Assert.Equal([Today.AddDays(-2), Today.AddDays(-1), Today], stats.Select(s => s.Date));
        Assert.All(stats, s => Assert.Null(s.CounterTotal));
    }

    // Only today's counter can still hold yesterday's total.
    [Fact]
    public void TodaysCounterIsReadAsAPartialDay()
    {
        var builder = new DailyStatsBuilder(Amsterdam, Today.AddDays(-1), Today, Today);
        var yesterday = new DateTime(2026, 10, 11, 8, 0, 0, DateTimeKind.Utc);
        var today = new DateTime(2026, 10, 12, 8, 0, 0, DateTimeKind.Utc);

        builder.Add(Reading(yesterday, counter: 3));
        builder.Add(Reading(yesterday.AddHours(8), counter: 9));
        builder.Add(Reading(today, counter: 9));
        builder.Add(Reading(today.AddHours(1), counter: 12));

        Assert.Equal([9.0, 3.0], builder.Build().Select(s => s.CounterTotal));
    }

    // The distance counter pairs with the energy counter, so it is read the same way: a finished
    // day by its peak, today by what came after the reset. A day the car stood still is 0 km, so
    // its standby use still counts against the period's distance.
    [Fact]
    public void TheDistanceCounterIsReadLikeTheEnergyCounter()
    {
        var builder = new DailyStatsBuilder(Amsterdam, Today.AddDays(-2), Today, Today);
        var parked = new DateTime(2026, 10, 10, 8, 0, 0, DateTimeKind.Utc);
        var yesterday = new DateTime(2026, 10, 11, 8, 0, 0, DateTimeKind.Utc);
        var today = new DateTime(2026, 10, 12, 8, 0, 0, DateTimeKind.Utc);

        builder.Add(Reading(parked, distance: 0));
        builder.Add(Reading(parked.AddHours(8), distance: 0));
        builder.Add(Reading(yesterday, distance: 12));
        builder.Add(Reading(yesterday.AddHours(8), distance: 30));
        builder.Add(Reading(today, distance: 30));
        builder.Add(Reading(today.AddHours(1), distance: 0));
        builder.Add(Reading(today.AddHours(2), distance: 5));

        Assert.Equal([0.0, 30.0, 5.0], builder.Build().Select(s => s.DistanceKm));
    }

    // Issue #570: a 2026 MG HS plug-in hybrid keeps its distance since delivery in the day counter
    // (issue #573), so every day of the period added the whole odometer, 6106 mi in a month on a
    // car with 746 mi on it. The odometer's gain stands in for a counter beyond it.
    [Fact]
    public void ADistanceCounterBeyondTheOdometer_GivesWayToTheOdometersGain()
    {
        var builder = new DailyStatsBuilder(Amsterdam, Today.AddDays(-2), Today, Today);
        var dayBefore = new DateTime(2026, 10, 9, 18, 0, 0, DateTimeKind.Utc);
        var drove = new DateTime(2026, 10, 10, 8, 0, 0, DateTimeKind.Utc);
        var parked = new DateTime(2026, 10, 11, 8, 0, 0, DateTimeKind.Utc);
        var today = new DateTime(2026, 10, 12, 8, 0, 0, DateTimeKind.Utc);

        builder.Add(Reading(dayBefore, distance: 1180.2, odometer: 1180.4));
        builder.Add(Reading(drove, distance: 1180.2, odometer: 1180.4));
        builder.Add(Reading(drove.AddHours(2), distance: 1201.0, odometer: 1201.1));
        builder.Add(Reading(parked, distance: 1201.0, odometer: 1201.1));
        builder.Add(Reading(today, distance: 1201.0, odometer: 1201.1));
        builder.Add(Reading(today.AddHours(1), distance: 1208.5, odometer: 1208.6));

        Assert.Equal([20.7, 0.0, 7.5], builder.Build().Select(s => s.DistanceKm));
    }

    [Fact]
    public void ADistanceCounterWithinTheOdometersGain_IsKept()
    {
        var builder = new DailyStatsBuilder(Amsterdam, Today.AddDays(-1), Today.AddDays(-1), Today);
        var dayBefore = new DateTime(2026, 10, 10, 18, 0, 0, DateTimeKind.Utc);
        var yesterday = new DateTime(2026, 10, 11, 8, 0, 0, DateTimeKind.Utc);

        builder.Add(Reading(dayBefore, odometer: 24000));
        builder.Add(Reading(yesterday, distance: 12, odometer: 24012.4));
        builder.Add(Reading(yesterday.AddHours(8), distance: 30, odometer: 24031));

        Assert.Equal(30.0, Assert.Single(builder.Build()).DistanceKm);
    }

    // A total the counter still held from the day before is that day's distance, counted there.
    [Fact]
    public void YesterdaysTotalLeftInTheCounter_IsNotCountedAgain()
    {
        var builder = new DailyStatsBuilder(Amsterdam, Today.AddDays(-2), Today.AddDays(-1), Today);
        var first = new DateTime(2026, 10, 10, 8, 0, 0, DateTimeKind.Utc);
        var second = new DateTime(2026, 10, 10, 22, 10, 0, DateTimeKind.Utc);

        builder.Add(Reading(first, distance: 0, odometer: 24000));
        builder.Add(Reading(first.AddHours(8), distance: 30, odometer: 24030));
        // 00:10 on the 11th in Amsterdam, before the car reset its counter.
        builder.Add(Reading(second, distance: 30, odometer: 24030));
        builder.Add(Reading(second.AddHours(10), distance: 5, odometer: 24035));

        Assert.Equal([30.0, 5.0], builder.Build().Select(s => s.DistanceKm));
    }

    // As an MG4 counts: 14 kWh over 59 km by lunch, charged, and 7.18 kWh over 47 km after it.
    [Fact]
    public void AChargeDuringTheDay_AddsUpTheCountersOnBothSidesOfIt()
    {
        var builder = new DailyStatsBuilder(Amsterdam, Today.AddDays(-2), Today, Today);
        var dayBefore = new DateTime(2026, 10, 10, 16, 0, 0, DateTimeKind.Utc);
        var charged = new DateTime(2026, 10, 11, 6, 0, 0, DateTimeKind.Utc);
        var today = new DateTime(2026, 10, 12, 6, 0, 0, DateTimeKind.Utc);

        builder.Add(Reading(dayBefore, counter: 0, distance: 0, odometer: 3000));
        builder.Add(Reading(dayBefore.AddHours(1), counter: 4.71, distance: 31, odometer: 3031));
        // Still yesterday's until the first drive.
        builder.Add(Reading(charged, counter: 4.71, distance: 31, odometer: 3031));
        builder.Add(Reading(charged.AddHours(1), counter: 0, distance: 0, odometer: 3031));
        builder.Add(Reading(charged.AddHours(4), counter: 14, distance: 59, odometer: 3090));
        builder.Add(Reading(charged.AddHours(5), counter: 0.07, distance: 0, odometer: 3090));
        builder.Add(Reading(charged.AddHours(9), counter: 7.18, distance: 47, odometer: 3137));
        // Today so far, with a charge at breakfast.
        builder.Add(Reading(today, counter: 7.18, distance: 47, odometer: 3137));
        builder.Add(Reading(today.AddHours(1), counter: 2.5, distance: 14, odometer: 3151));
        builder.Add(Reading(today.AddHours(2), counter: 0, distance: 0, odometer: 3151));
        builder.Add(Reading(today.AddHours(3), counter: 1.5, distance: 9, odometer: 3160));

        var days = builder.Build();

        Assert.Equal([4.71, 21.18, 4.0], days.Select(d => d.CounterTotal));
        Assert.Equal([31.0, 106.0, 23.0], days.Select(d => d.DistanceKm));
    }

    // Seven hundred metres down a mountain pass puts back more than half of what the car had used.
    [Fact]
    public void RegenerationDownALongHill_IsNoReset_AsTheDistanceGoesOn()
    {
        var builder = new DailyStatsBuilder(Amsterdam, Today.AddDays(-1), Today.AddDays(-1), Today);
        var yesterday = new DateTime(2026, 10, 11, 8, 0, 0, DateTimeKind.Utc);

        builder.Add(Reading(yesterday, counter: 0, distance: 0));
        builder.Add(Reading(yesterday.AddHours(1), counter: 1.6, distance: 6));
        builder.Add(Reading(yesterday.AddHours(2), counter: 0.7, distance: 19));
        builder.Add(Reading(yesterday.AddHours(3), counter: 5, distance: 41));

        Assert.Equal(5, Assert.Single(builder.Build()).CounterTotal);
    }

    // The two counters can come in different polls.
    [Fact]
    public void ACounterSeenAfterTheCarDroveOnFromACharge_StartsAgain()
    {
        var builder = new DailyStatsBuilder(Amsterdam, Today.AddDays(-1), Today.AddDays(-1), Today);
        var yesterday = new DateTime(2026, 10, 11, 8, 0, 0, DateTimeKind.Utc);

        builder.Add(Reading(yesterday, counter: 0, distance: 0));
        builder.Add(Reading(yesterday.AddHours(1), counter: 9.14, distance: 46));
        builder.Add(Reading(yesterday.AddHours(4), distance: 16));
        builder.Add(Reading(yesterday.AddHours(5), counter: 3.45, distance: 17));
        builder.Add(Reading(yesterday.AddHours(9), counter: 13.58, distance: 68));

        var day = Assert.Single(builder.Build());
        Assert.Equal((22.72, 114.0), (day.CounterTotal, day.DistanceKm));
    }

    // The counter was seen starting again overnight, so today's first reading is all today's.
    [Fact]
    public void TodayCountsFromTheLastReadingBeforeIt_AndAParkedDayUsesNothing()
    {
        var builder = new DailyStatsBuilder(Amsterdam, Today.AddDays(-2), Today, Today);
        var drove = new DateTime(2026, 10, 10, 8, 0, 0, DateTimeKind.Utc);

        builder.Add(Reading(drove, counter: 0, distance: 0));
        builder.Add(Reading(drove.AddHours(8), counter: 7.18, distance: 47));
        builder.Add(Reading(drove.AddDays(1), counter: 7.18, distance: 47));
        builder.Add(Reading(drove.AddDays(2), counter: 2.5, distance: 14));
        builder.Add(Reading(drove.AddDays(2).AddHours(1), counter: 6, distance: 33));

        var days = builder.Build();
        Assert.Equal([7.18, 0.0, 6.0], days.Select(d => d.CounterTotal));
        Assert.Equal([47.0, 0.0, 33.0], days.Select(d => d.DistanceKm));
    }

    // A charging day polled for its charge status only has no odometer reading of its own.
    [Fact]
    public void ADayWithoutAnOdometerReading_IsCheckedAgainstTheLastOneBeforeIt()
    {
        var builder = new DailyStatsBuilder(Amsterdam, Today.AddDays(-1), Today.AddDays(-1), Today);

        builder.Add(Reading(new DateTime(2026, 10, 9, 18, 0, 0, DateTimeKind.Utc), odometer: 1201.1));
        builder.Add(Reading(new DateTime(2026, 10, 11, 8, 0, 0, DateTimeKind.Utc), distance: 1201.0));

        Assert.Equal(0.0, Assert.Single(builder.Build()).DistanceKm);
    }

    // A fresh install has no reading before its first day, so that day's first reading starts it.
    [Fact]
    public void WithoutAnOdometerBeforeTheDay_ItsFirstReadingStartsIt()
    {
        var builder = new DailyStatsBuilder(Amsterdam, Today.AddDays(-1), Today.AddDays(-1), Today);
        var yesterday = new DateTime(2026, 10, 11, 8, 0, 0, DateTimeKind.Utc);

        builder.Add(Reading(yesterday, distance: 1180.2));
        builder.Add(Reading(yesterday.AddHours(1), distance: 1180.2, odometer: 1180.4));
        builder.Add(Reading(yesterday.AddHours(3), distance: 1192.0, odometer: 1192.1));

        Assert.Equal(11.7, Assert.Single(builder.Build()).DistanceKm);
    }

    [Fact]
    public void ACarWithoutOdometerReadings_KeepsItsDistanceCounter()
    {
        var builder = new DailyStatsBuilder(Amsterdam, Today.AddDays(-1), Today.AddDays(-1), Today);

        builder.Add(Reading(new DateTime(2026, 10, 11, 8, 0, 0, DateTimeKind.Utc), distance: 1201.0));

        Assert.Equal(1201.0, Assert.Single(builder.Build()).DistanceKm);
    }

    [Theory]
    [InlineData(new double[] { }, true, null)]
    [InlineData(new double[] { }, false, null)]
    // Yesterday's total carried over and no driving yet: nothing driven today, not unknown.
    [InlineData(new[] { 30.0, 30.0 }, true, 0.0)]
    [InlineData(new[] { 0.0, 0.0 }, false, 0.0)]
    [InlineData(new[] { 1.0, 2.0, 4.0 }, false, 4.0)]
    public void DistanceTotal_IsZeroRatherThanNullForADayWithoutDriving(double[] readings, bool isPartialDay, double? expected)
    {
        Assert.Equal(expected, DailyStatsBuilder.DistanceTotal(readings, isPartialDay));
    }

    [Fact]
    public void UtcRange_SpansTheLocalDays()
    {
        var (start, end) = DailyStatsBuilder.UtcRange(new DateOnly(2026, 10, 24), new DateOnly(2026, 10, 25), Amsterdam);

        // Summer time ends on the 25th, so that day lasts 25 hours.
        Assert.Equal(new DateTime(2026, 10, 23, 22, 0, 0, DateTimeKind.Utc), start);
        Assert.Equal(new DateTime(2026, 10, 25, 23, 0, 0, DateTimeKind.Utc), end);
    }
}

public class DailyEnergyCheckTests
{
    private static readonly DateOnly Today = new(2026, 11, 4);

    private static TelemetryHistoryPoint Reading(DateTime utc, double? counter, double? since, bool? charging = null) =>
        new(utc, null, null, counter, null, null, charging, null, null, null, null, null, null, null, null, since, null, null);

    private static IReadOnlyList<DailyStat> Build(DateOnly from, DateOnly to, params TelemetryHistoryPoint[] readings)
    {
        var builder = new DailyStatsBuilder(TimeZoneInfo.Utc, from, to, Today);
        foreach (var reading in readings) builder.Add(reading);
        return builder.Build();
    }

    // Issue #551: an MG ZS EV Long Range (2022), RecordedAt, PowerUsageOfDay and
    // PowerUsageSinceLastCharge as the reporter exported them. The day counter gains 33 to 35 kWh
    // at some polls while parked; the since-last-charge counter follows the state of charge.
    private static readonly (DateTime At, double Counter, double Since)[] ZsEv =
    [
        (new DateTime(2026, 11, 2, 13, 29, 42, DateTimeKind.Utc), 33.16, 8.86),
        (new DateTime(2026, 11, 2, 13, 30, 23, DateTimeKind.Utc), 33.16, 8.86),
        (new DateTime(2026, 11, 2, 13, 32, 35, DateTimeKind.Utc), 66.23, 8.86),
        (new DateTime(2026, 11, 2, 13, 34, 46, DateTimeKind.Utc), 66.23, 8.86),
        (new DateTime(2026, 11, 2, 13, 36, 58, DateTimeKind.Utc), 66.23, 8.86),
        (new DateTime(2026, 11, 2, 13, 39, 6, DateTimeKind.Utc), 66.23, 8.86),
        (new DateTime(2026, 11, 2, 18, 40, 37, DateTimeKind.Utc), 66.42, 8.95),
        (new DateTime(2026, 11, 2, 18, 41, 15, DateTimeKind.Utc), 66.42, 8.95),
        (new DateTime(2026, 11, 2, 18, 41, 53, DateTimeKind.Utc), 66.42, 8.95),
        (new DateTime(2026, 11, 2, 18, 42, 32, DateTimeKind.Utc), 66.42, 8.86),
        (new DateTime(2026, 11, 2, 18, 43, 10, DateTimeKind.Utc), 66.42, 8.86),
        (new DateTime(2026, 11, 2, 18, 43, 49, DateTimeKind.Utc), 66.42, 8.86),
        (new DateTime(2026, 11, 2, 18, 46, 0, DateTimeKind.Utc), 99.48, 8.86),
        (new DateTime(2026, 11, 2, 18, 48, 9, DateTimeKind.Utc), 99.48, 8.86),
        (new DateTime(2026, 11, 2, 18, 50, 21, DateTimeKind.Utc), 99.48, 8.86),
        (new DateTime(2026, 11, 2, 18, 52, 33, DateTimeKind.Utc), 99.48, 8.86),
        (new DateTime(2026, 11, 2, 20, 12, 39, DateTimeKind.Utc), 134.24, 9.61),
        (new DateTime(2026, 11, 3, 20, 12, 51, DateTimeKind.Utc), 34.67, 10.46),
        (new DateTime(2026, 11, 3, 21, 1, 6, DateTimeKind.Utc), 34.67, 10.46),
        (new DateTime(2026, 11, 3, 21, 2, 7, DateTimeKind.Utc), 34.67, 10.46),
        (new DateTime(2026, 11, 3, 21, 4, 19, DateTimeKind.Utc), 34.67, 10.46),
        (new DateTime(2026, 11, 3, 21, 6, 30, DateTimeKind.Utc), 34.67, 10.46),
        (new DateTime(2026, 11, 3, 21, 8, 38, DateTimeKind.Utc), 69.43, 10.55),
        (new DateTime(2026, 11, 3, 21, 9, 16, DateTimeKind.Utc), 69.52, 10.55),
        (new DateTime(2026, 11, 3, 21, 9, 55, DateTimeKind.Utc), 69.62, 10.55),
        (new DateTime(2026, 11, 3, 21, 10, 33, DateTimeKind.Utc), 69.71, 10.65),
        (new DateTime(2026, 11, 3, 21, 11, 11, DateTimeKind.Utc), 69.71, 10.65),
        (new DateTime(2026, 11, 3, 21, 11, 49, DateTimeKind.Utc), 69.71, 10.65),
        (new DateTime(2026, 11, 3, 21, 12, 27, DateTimeKind.Utc), 69.71, 10.65),
        (new DateTime(2026, 11, 3, 21, 13, 5, DateTimeKind.Utc), 69.71, 10.65),
        (new DateTime(2026, 11, 3, 21, 13, 43, DateTimeKind.Utc), 69.71, 10.65),
        (new DateTime(2026, 11, 3, 21, 14, 21, DateTimeKind.Utc), 69.71, 10.65),
        (new DateTime(2026, 11, 3, 21, 14, 59, DateTimeKind.Utc), 69.71, 10.65),
        (new DateTime(2026, 11, 3, 21, 15, 38, DateTimeKind.Utc), 69.71, 10.65),
        (new DateTime(2026, 11, 3, 21, 31, 20, DateTimeKind.Utc), 141.12, 11.12),
        (new DateTime(2026, 11, 3, 21, 33, 32, DateTimeKind.Utc), 141.12, 11.12),
        (new DateTime(2026, 11, 3, 21, 35, 43, DateTimeKind.Utc), 141.12, 11.12),
        (new DateTime(2026, 11, 3, 21, 37, 54, DateTimeKind.Utc), 141.12, 11.12),
        (new DateTime(2026, 11, 3, 21, 40, 6, DateTimeKind.Utc), 141.12, 11.12),
        (new DateTime(2026, 11, 3, 23, 8, 51, DateTimeKind.Utc), 141.12, 11.12),
    ];

    [Fact]
    public void ZsEv_ADayCounterThatOutrunsTheBattery_IsFlagged_AndTheBatteryCounterGivesTheDay()
    {
        var stats = Build(new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 3),
            [.. ZsEv.Select(r => Reading(r.At, r.Counter, r.Since, charging: false))]);

        Assert.Equal((134.24, 0.75, true), (stats[0].CounterTotal, stats[0].SinceChargeTotal, stats[0].CounterUnbacked));
        // The 3rd also gets the 0.85 kWh the car lost while parked since the evening before.
        Assert.Equal((141.12, 1.51, true), (stats[1].CounterTotal, stats[1].SinceChargeTotal, stats[1].CounterUnbacked));
    }

    // A day with one poll has no rises to compare, but 34.67 kWh is more than the 10.46 kWh that
    // had left the battery since it was last charged.
    [Fact]
    public void ZsEv_ASinglePollDay_IsFlaggedAgainstWhatLeftTheBatterySinceTheLastCharge()
    {
        var stats = Build(new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 3),
            Reading(ZsEv[16].At, ZsEv[16].Counter, ZsEv[16].Since),
            Reading(ZsEv[17].At, ZsEv[17].Counter, ZsEv[17].Since));

        var day = Assert.Single(stats);
        Assert.Equal((0.85, true), (day.SinceChargeTotal, day.CounterUnbacked));
    }

    [Fact]
    public void ADayCounterThatRisesWithTheBattery_IsTrusted()
    {
        var day = new DateTime(2026, 11, 2, 7, 0, 0, DateTimeKind.Utc);

        var stat = Assert.Single(Build(new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 2),
            Reading(day, 0.4, 20.0),
            Reading(day.AddHours(1), 1.9, 21.5),
            Reading(day.AddHours(9), 5.4, 25.0)));

        Assert.Equal((5.4, 5.0, false), (stat.CounterTotal, stat.SinceChargeTotal, stat.CounterUnbacked));
    }

    // Regeneration takes energy back off the since-last-charge counter, which a day counter
    // may leave out: 7.5 kWh against 5.5 kWh net, a day after a charge, is still a sound day.
    [Fact]
    public void Regeneration_DoesNotFlagASoundDayCounter()
    {
        var day = new DateTime(2026, 11, 2, 7, 0, 0, DateTimeKind.Utc);

        var stat = Assert.Single(Build(new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 2),
            Reading(day, 0.6, 0.5),
            Reading(day.AddHours(1), 7.5, 6.0)));

        Assert.False(stat.CounterUnbacked);
    }

    // Charged at lunch: the since-last-charge counter starts again from zero, and the day can
    // hold more than it does now.
    [Fact]
    public void AChargeDuringTheDay_StartsTheBatteryCounterAgain_WithoutFlaggingTheDay()
    {
        var day = new DateTime(2026, 11, 2, 7, 0, 0, DateTimeKind.Utc);

        var stat = Assert.Single(Build(new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 2),
            Reading(day, 0, 20.0),
            Reading(day.AddHours(2), 10.0, 30.0),
            Reading(day.AddHours(5), 10.0, 30.0, charging: true),
            Reading(day.AddHours(8), 10.5, 0.5),
            Reading(day.AddHours(10), 13.5, 3.5)));

        Assert.Equal((13.5, 13.5, false), (stat.CounterTotal, stat.SinceChargeTotal, stat.CounterUnbacked));
    }

    [Fact]
    public void ACarWithoutASinceLastChargeCounter_KeepsItsDayCounter()
    {
        var day = new DateTime(2026, 11, 2, 7, 0, 0, DateTimeKind.Utc);

        var stat = Assert.Single(Build(new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 2),
            Reading(day, 1.0, null),
            Reading(day.AddHours(1), 60.0, null)));

        Assert.Equal((60.0, null, false), (stat.CounterTotal, stat.SinceChargeTotal, stat.CounterUnbacked));
    }
}

public class TelemetryRepositoryDailyStatsTests
{
    [Fact]
    public async Task GetDailyStats_FoldsTheStoredReadingsIntoDays()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        var day = new DateTime(2026, 3, 2, 9, 0, 0, DateTimeKind.Utc);
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = day, EvSocPercent = 50, PowerUsageOfDay = 1.5 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = day.AddHours(4), EvSocPercent = 30, PowerUsageOfDay = 4.0 },
            // A position-only row says nothing about the day's figures.
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = day.AddHours(5), Latitude = 52, Longitude = 5 });
        await db.SaveChangesAsync(ct);

        var stats = await new TelemetryRepository(db).GetDailyStatsAsync(
            vehicle.Id, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 3), TimeZoneInfo.Utc, new DateOnly(2026, 10, 12), ct);

        Assert.Equal(3, stats.Count);
        var march2 = stats[1];
        Assert.Equal(40, march2.EvSocPercent);
        Assert.Equal(4.0, march2.CounterTotal);
        Assert.Null(stats[0].EvSocPercent);
    }

    // The first day of the span starts its since-last-charge share from the last reading before
    // it, so a day reads the same alone as inside a longer span.
    [Fact]
    public async Task GetDailyStats_StartsTheBatteryCounterFromTheReadingBeforeThePeriod()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        var evening = new DateTime(2026, 11, 2, 20, 12, 0, DateTimeKind.Utc);
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = evening.AddHours(-1), PowerUsageSinceLastCharge = 9.0 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = evening, PowerUsageSinceLastCharge = 9.61 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = evening.AddDays(1), PowerUsageOfDay = 34.67, PowerUsageSinceLastCharge = 10.46 });
        await db.SaveChangesAsync(ct);
        var repo = new TelemetryRepository(db);

        var alone = await repo.GetDailyStatsAsync(
            vehicle.Id, new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 3), TimeZoneInfo.Utc, new DateOnly(2026, 11, 4), ct);
        var inSpan = await repo.GetDailyStatsAsync(
            vehicle.Id, new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 3), TimeZoneInfo.Utc, new DateOnly(2026, 11, 4), ct);

        Assert.Equal(0.85, Assert.Single(alone).SinceChargeTotal);
        Assert.Equal(0.85, inSpan[1].SinceChargeTotal);
    }

    // The odometer a day's distance is checked from is the last reading before it, the same alone
    // as inside a longer span. The rows before the day are status polls, with the 12 V reading the
    // odometer comes with.
    [Fact]
    public async Task GetDailyStats_ChecksTheDistanceFromTheOdometerBeforeThePeriod()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        var morning = new DateTime(2026, 11, 3, 8, 0, 0, DateTimeKind.Utc);
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = morning.AddDays(-2), BatteryVoltage = 12.4, OdometerKm = 1170.0 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = morning.AddDays(-1), BatteryVoltage = 12.4, OdometerKm = 1180.4 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = morning, MileageOfTheDay = 1180.2, OdometerKm = 1180.4 },
            new TelemetrySnapshot { VehicleId = vehicle.Id, RecordedAt = morning.AddHours(2), MileageOfTheDay = 1201.0, OdometerKm = 1201.1 });
        await db.SaveChangesAsync(ct);
        var repo = new TelemetryRepository(db);

        var alone = await repo.GetDailyStatsAsync(
            vehicle.Id, new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 3), TimeZoneInfo.Utc, new DateOnly(2026, 11, 4), ct);
        var inSpan = await repo.GetDailyStatsAsync(
            vehicle.Id, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 3), TimeZoneInfo.Utc, new DateOnly(2026, 11, 4), ct);

        Assert.Equal(20.7, Assert.Single(alone).DistanceKm);
        Assert.Equal(20.7, inSpan[2].DistanceKm);
    }
}

public class TelemetryRepositoryDailyStatsCacheTests
{
    private static readonly TimeZoneInfo Amsterdam = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");

    // 14:00 on 12 October in Amsterdam (UTC+2).
    private static readonly DateTimeOffset Now = new(2026, 10, 12, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 10, 12);

    private sealed record Setup(AppDbContext Db, TelemetryRepository Repo, int VehicleId, FixedTimeProvider Clock) : IAsyncDisposable
    {
        public async Task AddReadingAsync(DateTime utc, double soc, CancellationToken ct)
        {
            Db.TelemetrySnapshots.Add(new TelemetrySnapshot { VehicleId = VehicleId, RecordedAt = utc, EvSocPercent = soc });
            await Db.SaveChangesAsync(ct);
        }

        public Task<IReadOnlyList<DailyStat>> StatsAsync(DateOnly from, DateOnly to, CancellationToken ct) =>
            Repo.GetDailyStatsAsync(VehicleId, from, to, Amsterdam, ZoneTime.DateOf(Clock.GetUtcNow().UtcDateTime, Amsterdam), ct);

        public ValueTask DisposeAsync() => Db.DisposeAsync();
    }

    private static async Task<Setup> SetupAsync(DateTimeOffset now)
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync();
        var clock = new FixedTimeProvider(now);
        var repo = new TelemetryRepository(db, cache: new MemoryCache(new MemoryCacheOptions()), time: clock);
        return new Setup(db, repo, vehicle.Id, clock);
    }

    [Fact]
    public async Task AFinishedDay_IsReadOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var setup = await SetupAsync(Now);
        var yesterday = new DateTime(2026, 10, 11, 8, 0, 0, DateTimeKind.Utc);
        await setup.AddReadingAsync(yesterday, 40, ct);

        var first = await setup.StatsAsync(Today.AddDays(-1), Today, ct);
        // Nothing lands on a finished day in practice; here it shows the answer came from the cache.
        await setup.AddReadingAsync(yesterday.AddHours(1), 80, ct);
        var second = await setup.StatsAsync(Today.AddDays(-1), Today, ct);

        Assert.Equal(40, first[0].EvSocPercent);
        Assert.Equal(40, second[0].EvSocPercent);
    }

    [Fact]
    public async Task Today_IsReadEveryTime()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var setup = await SetupAsync(Now);
        var morning = new DateTime(2026, 10, 12, 7, 0, 0, DateTimeKind.Utc);
        await setup.AddReadingAsync(morning, 40, ct);

        await setup.StatsAsync(Today, Today, ct);
        await setup.AddReadingAsync(morning.AddHours(1), 80, ct);
        var stats = await setup.StatsAsync(Today, Today, ct);

        Assert.Equal(60, Assert.Single(stats).EvSocPercent);
    }

    [Fact]
    public async Task ADayEndedWithinTheHour_IsReadAgain()
    {
        var ct = TestContext.Current.CancellationToken;
        // 00:30 on 12 October in Amsterdam: yesterday ended half an hour ago.
        await using var setup = await SetupAsync(new DateTimeOffset(2026, 10, 11, 22, 30, 0, TimeSpan.Zero));
        var lateEvening = new DateTime(2026, 10, 11, 21, 0, 0, DateTimeKind.Utc);
        await setup.AddReadingAsync(lateEvening, 40, ct);

        await setup.StatsAsync(Today.AddDays(-1), Today, ct);
        // A message folded into the last row before midnight.
        await setup.AddReadingAsync(lateEvening.AddMinutes(59), 80, ct);
        var stats = await setup.StatsAsync(Today.AddDays(-1), Today, ct);

        Assert.Equal(60, stats[0].EvSocPercent);
    }

    [Fact]
    public async Task APeriodWithCachedAndUncachedDays_AnswersAsAColdRead()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var setup = await SetupAsync(Now);
        for (var day = 1; day <= 10; day += 3)
            await setup.AddReadingAsync(new DateTime(2026, 10, day, 9, 0, 0, DateTimeKind.Utc), day * 5, ct);
        var from = new DateOnly(2026, 10, 1);

        // The middle of the period is cached first, then the whole of it is asked for.
        await setup.StatsAsync(new DateOnly(2026, 10, 4), new DateOnly(2026, 10, 7), ct);
        var warm = await setup.StatsAsync(from, Today, ct);
        var cold = await new TelemetryRepository(setup.Db).GetDailyStatsAsync(setup.VehicleId, from, Today, Amsterdam, Today, ct);

        Assert.Equal(cold, warm);
        Assert.Equal(12, warm.Count);
    }
}
