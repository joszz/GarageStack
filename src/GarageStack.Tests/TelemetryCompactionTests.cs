using GarageStack.Core.Helpers;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

public class TelemetryCompactionTests
{
    // On a quarter-hour, so T0.AddMinutes(15) starts the next window.
    private static readonly DateTime T0 = new(2025, 3, 1, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void AWindow_KeepsItsLastRow_FilledWithTheNewestEarlierValueOfEachField()
    {
        var first = new TelemetrySnapshot { Id = 1, RecordedAt = T0, FuelLevelPercent = 50, OdometerKm = 1000, EngineRunning = true };
        var second = new TelemetrySnapshot { Id = 2, RecordedAt = T0.AddMinutes(5), FuelLevelPercent = 49, BatteryVoltage = 12.6 };
        var last = new TelemetrySnapshot { Id = 3, RecordedAt = T0.AddMinutes(14), Latitude = 52.0, EngineRunning = false };

        var folded = TelemetryCompaction.Fold([last, first, second]);

        Assert.Equal([1L, 2L], folded.Select(r => r.Id).Order());
        Assert.Equal(T0.AddMinutes(14), last.RecordedAt);
        Assert.Equal(49.0, last.FuelLevelPercent);
        Assert.Equal(1000.0, last.OdometerKm);
        Assert.Equal(12.6, last.BatteryVoltage);
        Assert.Equal(52.0, last.Latitude);
        Assert.False(last.EngineRunning);
    }

    [Fact]
    public void RowsInDifferentWindows_StaySeparate()
    {
        var rows = new[]
        {
            new TelemetrySnapshot { Id = 1, RecordedAt = T0.AddMinutes(14).AddSeconds(59), FuelLevelPercent = 50 },
            new TelemetrySnapshot { Id = 2, RecordedAt = T0.AddMinutes(15), FuelLevelPercent = 49 },
        };

        Assert.Empty(TelemetryCompaction.Fold(rows));
        Assert.Equal(50.0, rows[0].FuelLevelPercent);
    }

    [Fact]
    public void ACounterReset_CutsTheWindow_SoTheTotalBeforeItSurvives()
    {
        // The day's counters reach 125 km and 6.5 L, then start again from zero within the window.
        var early = new TelemetrySnapshot { Id = 1, RecordedAt = T0.AddMinutes(1), MileageOfTheDay = 120, PowerUsageOfDay = 640 };
        var dayTotal = new TelemetrySnapshot { Id = 2, RecordedAt = T0.AddMinutes(4), MileageOfTheDay = 125, PowerUsageOfDay = 650 };
        var reset = new TelemetrySnapshot { Id = 3, RecordedAt = T0.AddMinutes(6), MileageOfTheDay = 0 };
        var after = new TelemetrySnapshot { Id = 4, RecordedAt = T0.AddMinutes(10), FuelLevelPercent = 40 };

        var folded = TelemetryCompaction.Fold([early, dayTotal, reset, after]);

        Assert.Equal([1L, 3L], folded.Select(r => r.Id).Order());
        Assert.Equal(125.0, dayTotal.MileageOfTheDay);
        Assert.Equal(650.0, dayTotal.PowerUsageOfDay);
        Assert.Equal(0.0, after.MileageOfTheDay);
        Assert.Null(after.PowerUsageOfDay);
    }

    // A parked car may send 0 outside without having measured it, right after the drive that did measure.
    [Theory]
    [InlineData(20.0, true, false, 20.0)] // Unmeasured: the drive's reading stays.
    [InlineData(20.0, true, null, 20.0)]
    [InlineData(20.0, true, true, 0.0)] // Switched on, a 0 is a reading.
    [InlineData(3.0, true, false, 0.0)] // Cold enough to have come down to it.
    [InlineData(0.0, false, false, 0.0)] // Nothing in the window to check it against.
    public void AParkedZeroOutside_DoesNotReplaceAMeasuredTemperature(
        double earlier, bool earlierRunning, bool? running, double expected)
    {
        var drive = new TelemetrySnapshot { Id = 1, RecordedAt = T0.AddMinutes(1), ExteriorTemperature = earlier, EngineRunning = earlierRunning };
        var last = new TelemetrySnapshot { Id = 2, RecordedAt = T0.AddMinutes(9), ExteriorTemperature = 0, EngineRunning = running };

        TelemetryCompaction.Fold([drive, last]);

        Assert.Equal(expected, last.ExteriorTemperature);
    }

    // The 0 counts as sent by the parked car, although the row that is kept says it was switched on.
    [Fact]
    public void AParkedZeroOutside_IsJudgedByItsOwnRow()
    {
        var drive = new TelemetrySnapshot { Id = 1, RecordedAt = T0.AddMinutes(1), ExteriorTemperature = 20, EngineRunning = true };
        var parked = new TelemetrySnapshot { Id = 2, RecordedAt = T0.AddMinutes(5), ExteriorTemperature = 0, EngineRunning = false };
        var last = new TelemetrySnapshot { Id = 3, RecordedAt = T0.AddMinutes(9), EngineRunning = true };

        TelemetryCompaction.Fold([drive, parked, last]);

        Assert.Equal((20.0, true), (last.ExteriorTemperature, last.EngineRunning));
    }

    [Theory]
    [InlineData(null, 20.0)] // One short trip on a warm day.
    [InlineData(8.0, 14.0)] // With a cold morning before it, which must not make the zeros count.
    public void ADaysOutsideTemperature_ComesOutTheSameFromCompactedRows(double? morning, double mean)
    {
        var rows = new List<TelemetrySnapshot>
        {
            new() { Id = 1, RecordedAt = T0.AddHours(-4), ExteriorTemperature = morning, EngineRunning = false },
            new() { Id = 2, RecordedAt = T0.AddMinutes(1), ExteriorTemperature = 20, EngineRunning = true },
            new() { Id = 3, RecordedAt = T0.AddMinutes(11), ExteriorTemperature = 0, EngineRunning = false },
            new() { Id = 4, RecordedAt = T0.AddHours(1), ExteriorTemperature = 0, EngineRunning = false },
        };

        Assert.Equal(mean, OutsideMean(rows));
        var folded = TelemetryCompaction.Fold(rows);
        Assert.Single(folded);
        Assert.Equal(mean, OutsideMean(rows.Except(folded)));
    }

    private static double? OutsideMean(IEnumerable<TelemetrySnapshot> rows)
    {
        var day = DateOnly.FromDateTime(T0);
        var builder = new DailyStatsBuilder(TimeZoneInfo.Utc, day, day, day);
        foreach (var row in rows) builder.Add(TelemetryHistoryPoint.FromSnapshot(row));
        return Assert.Single(builder.Build()).ExteriorTemperature;
    }

    [Fact]
    public void CompactedRows_ComeOutUnchanged()
    {
        var rows = new List<TelemetrySnapshot>
        {
            new() { Id = 1, RecordedAt = T0, MileageOfTheDay = 120 },
            new() { Id = 2, RecordedAt = T0.AddMinutes(4), MileageOfTheDay = 125 },
            new() { Id = 3, RecordedAt = T0.AddMinutes(6), MileageOfTheDay = 0 },
            new() { Id = 4, RecordedAt = T0.AddMinutes(20), OdometerKm = 1000 },
        };
        var kept = rows.Except(TelemetryCompaction.Fold(rows)).ToList();

        Assert.Empty(TelemetryCompaction.Fold(kept));
    }

    [Fact]
    public void WindowStart_IsTheQuarterHourATimeFallsIn()
    {
        Assert.Equal(T0.AddMinutes(15), TelemetryCompaction.WindowStart(T0.AddMinutes(29).AddSeconds(59)));
        Assert.Equal(DateTimeKind.Utc, TelemetryCompaction.WindowStart(T0.AddMinutes(1)).Kind);
    }
}
