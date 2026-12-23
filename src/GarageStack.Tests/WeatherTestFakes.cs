using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

/// <summary>A forecast that says the same every hour, and remembers which spots were asked.</summary>
internal sealed class FakeWeatherClient : IWeatherClient
{
    public bool Enabled { get; set; } = true;

    /// <summary>The temperature every hour; null gives no forecast at all.</summary>
    public double? TemperatureC { get; set; }

    public double PrecipitationMm { get; set; }

    public int PrecipitationProbability { get; set; }

    /// <summary>Hours that differ from the rest, by their start (UTC).</summary>
    public Dictionary<DateTime, WeatherHour> Hours { get; } = [];

    /// <summary>The first hour the forecast covers; the start of the current day when not set.</summary>
    public DateTime? From { get; set; }

    /// <summary>How many days of hours the forecast covers.</summary>
    public int Days { get; set; } = 3;

    public List<(double Latitude, double Longitude)> Asked { get; } = [];

    public Task<WeatherForecast?> GetForecastAsync(double latitude, double longitude, CancellationToken ct = default)
    {
        if (!Enabled) return Task.FromResult<WeatherForecast?>(null);
        Asked.Add((latitude, longitude));
        if (TemperatureC is null && Hours.Count == 0) return Task.FromResult<WeatherForecast?>(null);

        var first = From ?? ClimateScheduleTestWorker.Now.UtcDateTime.Date;
        var hours = Enumerable.Range(0, Days * 24)
            .Select(i => first.AddHours(i))
            .Select(start => Hours.GetValueOrDefault(start) ??
                             new WeatherHour(start, TemperatureC, PrecipitationMm, PrecipitationProbability))
            .ToList();
        return Task.FromResult<WeatherForecast?>(new WeatherForecast(hours));
    }
}

/// <summary>Departures from any place, as given: what a departure schedule learns its routine from.</summary>
internal sealed class FakeDepartureSource : IDepartureSource
{
    public List<DateTime> Departures { get; } = [];

    /// <summary>Every weekday of the eight weeks before <paramref name="nowUtc"/>, at <paramref name="localTime"/> in Amsterdam.</summary>
    public void LeaveOnWeekdays(DateTime nowUtc, TimeOnly localTime)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");
        var today = GarageStack.Core.Helpers.ZoneTime.DateOf(nowUtc, zone);
        for (var date = today.AddDays(-56); date < today; date = date.AddDays(1))
        {
            if (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
            Departures.Add(GarageStack.Core.Helpers.ZoneTime.WallClockToUtc(date.ToDateTime(localTime), zone));
        }
    }

    public Task<IReadOnlyList<DateTime>> DeparturesAsync(
        CommutePlace place, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<DateTime>>([.. Departures.Where(d => d >= fromUtc && d < toUtc)]);
}
