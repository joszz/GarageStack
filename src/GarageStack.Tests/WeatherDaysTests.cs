using GarageStack.Core.Helpers;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

public class WeatherDaysTests
{
    private static readonly TimeZoneInfo Amsterdam = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");
    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    // A week from midnight UTC, as Open-Meteo gives it: the temperature is the hour of the day (UTC).
    private static WeatherForecast Week() => new([.. Enumerable.Range(0, 7 * 24)
        .Select(i => Now.Date.AddHours(i))
        .Select(at => new WeatherHour(at, at.Hour, 0.1, at.Hour))]);

    [Fact]
    public void From_AddsTheHoursUpPerLocalDay()
    {
        var days = WeatherDays.From(Week(), Amsterdam, Now);

        // Friday in Amsterdam starts at Thursday 23:00 UTC and ends at Friday 23:00.
        Assert.Equal(new WeatherDay(new DateOnly(2026, 12, 25), 0, 23, 2.4, 23), days[1]);
        Assert.Equal(new DateOnly(2026, 12, 24), days[0].Date);
        Assert.Equal(WeatherDays.Count, days.Count);
    }

    [Fact]
    public void From_LeavesOutADayTheForecastCoversOnlyInPart()
    {
        var auckland = TimeZoneInfo.FindSystemTimeZoneById("Pacific/Auckland");

        // Already the 25th there; the forecast ends halfway through the 31st.
        var days = WeatherDays.From(Week(), auckland, Now);

        Assert.Equal(new DateOnly(2026, 12, 25), days[0].Date);
        Assert.Equal(new DateOnly(2026, 12, 30), days[^1].Date);
    }

    [Fact]
    public void From_IsEmptyWithoutTemperatures() =>
        Assert.Empty(WeatherDays.From(new WeatherForecast([new WeatherHour(Now, null, 1, 90)]), Amsterdam, Now));
}
