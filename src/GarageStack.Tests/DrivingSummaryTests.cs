using System.Globalization;
using GarageStack.Core.Helpers;
using GarageStack.Core.Models;
using GarageStack.Worker.Services;

namespace GarageStack.Tests;

public class DrivingSummaryTests
{
    private static readonly DateOnly Monday = new(2026, 11, 23);

    private static TripSummaryDto Trip(double km) =>
        new(0, 1, DateTime.UtcNow, DateTime.UtcNow, km, 10, null, null, null, null, 0);

    private static DailyStat Day(int offset, double? counter, double? km, double? since = null, bool unbacked = false) =>
        new(Monday.AddDays(offset), null, null, null, null, null, null, null, counter, since, unbacked, km);

    [Fact]
    public void AHybridsWeek_IsItsTripsCountedDistanceAndFuel()
    {
        var figures = DrivingSummary.Build(
            [Trip(40), Trip(38), Trip(20)],
            [Day(-7, 360, 60), Day(-6, 0, 0), Day(-5, 252, 42)],
            "hev");

        Assert.Equal(new DrivingSummaryFigures(3, 102, 6.12, null, 6), figures);
    }

    [Fact]
    public void ABevsEnergy_TakesTheSinceChargeCounter_OnADayTheDayCounterRanPastIt()
    {
        var figures = DrivingSummary.Build(
            [Trip(30)], [Day(-7, 4.5, 30), Day(-6, 134, 4, since: 0.6, unbacked: true)], "bev");

        Assert.Equal(5.1, figures.EnergyKwh!.Value, 6);
        Assert.Equal(15, figures.PerHundredKm!.Value, 6);
        Assert.Null(figures.FuelLitres);
    }

    // The statistics page shows 79.6 kWh for this: a 43 kWh pack the car counts as 54.
    [Fact]
    public void ABevsEnergy_FitsItsConfiguredPack()
    {
        var figures = DrivingSummary.Build([Trip(530)], [Day(-7, 100, 530)], "bev", DrivingSummary.EnergyScale("bev", 43, 54));

        Assert.Equal(79.63, figures.EnergyKwh!.Value, 2);
        Assert.Equal(15.02, figures.PerHundredKm!.Value, 2);
    }

    [Theory]
    [InlineData("bev", null, 54.0, 1.0)]
    [InlineData("bev", null, null, 1.0)]
    [InlineData("bev", 43.0, 0.0, null)]
    [InlineData("bev", 43.0, null, null)]
    [InlineData("phev", 29.0, 72.5, 0.4)]
    // MG's nominal 72.5 kWh for a pack nobody configured says nothing.
    [InlineData("phev", null, 72.5, null)]
    public void EnergyScale_TrustsTheReportedPackOfABevOnly(string vehicleType, double? configured, double? reported, double? expected)
    {
        Assert.Equal(expected, DrivingSummary.EnergyScale(vehicleType, configured, reported));
    }

    [Fact]
    public void ABevWhosePackCannotBeTold_GetsNoEnergy()
    {
        var figures = DrivingSummary.Build([Trip(9)], [Day(-7, 2, 9)], "bev", energyScale: null);

        Assert.Equal(new DrivingSummaryFigures(1, 9, null, null, null), figures);
    }

    [Fact]
    public void APlugInHybrid_GetsNoEnergy_AndAPeriodWithoutCountedDistance_TheTrips()
    {
        var figures = DrivingSummary.Build([Trip(12.5), Trip(7.5)], [Day(-7, 9, null)], "phev");

        Assert.Equal(new DrivingSummaryFigures(2, 20, null, null, null), figures);
        Assert.True(figures.HasDriving);
        Assert.False(DrivingSummary.Build([], [Day(-7, 0, 0)], "hev").HasDriving);
    }

    [Fact]
    public void ADayWithDrivingAndNoEnergy_MakesTheTotalPartial_AndAParkedOneDoesNot()
    {
        DailyStat Day(int day, double? km, double? kwh, bool unknown = false) =>
            new(new DateOnly(2026, 11, day), null, null, null, null, null, null, null, kwh, DistanceKm: km, EnergyUnknown: unknown);

        Assert.True(DrivingSummary.Build([], [Day(16, 100, 15), Day(17, 300, null, unknown: true)], "bev").Partial);
        Assert.False(DrivingSummary.Build([], [Day(16, 100, 15), Day(17, 0, null), Day(18, null, null)], "bev").Partial);
        // A car that counts, on a day its energy counter did not come through: its total stays in the summary.
        Assert.False(DrivingSummary.Build([], [Day(16, 100, 15), Day(17, 300, null)], "bev").Partial);
        Assert.False(DrivingSummary.Build([], [Day(16, 100, 650), Day(17, 300, null)], "hev").Partial);
    }

    [Fact]
    public void TooLittleDriving_HasNoConsumption()
    {
        Assert.Null(DrivingSummary.Build([Trip(3)], [Day(-7, 20, 3)], "hev").PerHundredKm);
    }
}

public class DrivingSummaryServiceTests
{
    // Nobody asked: not worked out, so it does not land in the bell either.
    [Fact]
    public void Wanted_IsWhatADeviceSwitchedOnOrAWebhookTakes()
    {
        static Webhook Hook(params string[] categories) => new() { Categories = [.. categories] };
        var device = new PushSubscription { IncludedCategories = [NotificationCategories.MonthlySummary] };

        Assert.Empty(DrivingSummaryService.Wanted([], [Hook(NotificationCategories.LowTyre)]));
        Assert.Equal([NotificationCategories.MonthlySummary], DrivingSummaryService.Wanted([device], []));
        Assert.Equal([NotificationCategories.WeeklySummary],
            DrivingSummaryService.Wanted([], [Hook(NotificationCategories.WeeklySummary)]));
        Assert.Equal(2, DrivingSummaryService.Wanted([], [Hook()]).Count);
    }

    private static readonly HashSet<string> Both = [NotificationCategories.WeeklySummary, NotificationCategories.MonthlySummary];

    [Fact]
    public void TheWeek_IsDueOnMondayMorning_ForTheMondayToSundayBefore()
    {
        var due = DrivingSummaryService.Due(new DateTime(2026, 11, 23, 8, 30, 0), Both);

        Assert.Equal([new DrivingSummaryService.DueSummary("weekly-summary", new(2026, 11, 16), new(2026, 11, 22))], due);
        Assert.Empty(DrivingSummaryService.Due(new DateTime(2026, 11, 23, 7, 59, 0), Both));
        Assert.Empty(DrivingSummaryService.Due(new DateTime(2026, 11, 24, 9, 0, 0), Both));
    }

    [Fact]
    public void TheMonth_IsDueOnTheFirst_AndNeitherWithoutADeviceThatWantsIt()
    {
        var first = new DateTime(2026, 12, 1, 10, 0, 0);

        Assert.Equal(
            [new DrivingSummaryService.DueSummary("monthly-summary", new(2026, 11, 1), new(2026, 11, 30))],
            DrivingSummaryService.Due(first, Both));
        Assert.Empty(DrivingSummaryService.Due(first, new HashSet<string> { NotificationCategories.WeeklySummary }));
        Assert.Empty(DrivingSummaryService.Due(new DateTime(2026, 11, 23, 9, 0, 0), new HashSet<string>()));
    }

    [Fact]
    public void TheNotification_SaysTheDistanceTripsAndFuel_InTheNotificationLanguage()
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            var strings = WorkerLocalizer.Notifications();
            var week = new DrivingSummaryService.DueSummary("weekly-summary", new(2026, 11, 16), new(2026, 11, 22));
            var month = new DrivingSummaryService.DueSummary("monthly-summary", new(2026, 10, 1), new(2026, 10, 31));
            var figures = new DrivingSummaryFigures(12, 1312.4, 81.26, null, 6.19);

            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
            Assert.Equal(("Your week: 1,312 km", "12 trips · 81.3 L of fuel · 6.2 L/100 km"),
                DrivingSummaryService.Compose(week, figures, strings));
            Assert.Equal("1 trip · 4.5 kWh",
                DrivingSummaryService.Compose(week, new DrivingSummaryFigures(1, 30, null, 4.5, null), strings).Body);
            // A day's energy is missing from the total, not from the consumption.
            Assert.Equal("2 trips · 15.0 kWh/100 km",
                DrivingSummaryService.Compose(week, new DrivingSummaryFigures(2, 400, null, 15, 15, Partial: true), strings).Body);

            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("nl");
            Assert.Equal(("Jouw oktober: 1.312 km", "12 ritten · 81,3 L brandstof · 6,2 L/100 km"),
                DrivingSummaryService.Compose(month, figures, strings));

            // "En" and not "Votre" or "Le mois de": it reads right before every French month.
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr");
            Assert.Equal(("En octobre\u00a0: 1\u202f312 km", "12 trajets · 81,3 L de carburant · 6,2 L/100 km"),
                DrivingSummaryService.Compose(month, figures, strings));
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    [Theory]
    [InlineData("hev", 450.0, 4.5)]
    [InlineData("bev", 7.25, null)]
    [InlineData("phev", 3.0, null)]
    [InlineData("unknown", 3.0, null)]
    public void ATripsFuel_IsInLitres_ForAPlainHybridOnly(string vehicleType, double counterUsed, double? expected)
    {
        Assert.Equal(expected, DrivingSummary.TripFuelLitres(counterUsed, vehicleType));
        Assert.Null(DrivingSummary.TripFuelLitres(null, vehicleType));
    }

    [Fact]
    public void ADayOfABev_WithAnUnbackedCounter_UsesTheSinceChargeCounter()
    {
        var day = new DailyStat(new DateOnly(2026, 11, 23), null, null, null, null, null, null, null,
            CounterTotal: 40, SinceChargeTotal: 9, CounterUnbacked: true);

        Assert.Equal(9, DrivingSummary.DayUsed(day, "bev"));
        Assert.Equal(0.4, DrivingSummary.DayUsed(day, "hev"));
        Assert.Null(DrivingSummary.DayUsed(day, "phev"));
    }
}
