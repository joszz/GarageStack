using System.Net;
using GarageStack.Core.Configuration;
using GarageStack.Data.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

/// <summary>
/// The Open-Meteo client against an answer shaped like the service's own (unix times, hourly
/// arrays, a null where a model has no value): what is asked, what is read, and how often.
/// </summary>
public class OpenMeteoApiClientTests
{
    private const string Answer = """
        {"latitude":52.38,"longitude":4.9,"generationtime_ms":0.1,"utc_offset_seconds":0,"timezone":"GMT",
         "hourly_units":{"time":"unixtime","temperature_2m":"°C","precipitation":"mm","precipitation_probability":"%"},
         "hourly":{"time":[1766361600,1766365200,1766368800],
                   "temperature_2m":[-1.4,-0.6,null],
                   "precipitation":[0.0,0.4,1.2],
                   "precipitation_probability":[5,55,80]}}
        """;

    private static readonly WeatherOptions On = new() { Enabled = true };

    private static OpenMeteoApiClient Client(FakeHttpHandler handler, WeatherOptions? options = null) =>
        new(new FakeHttpClientFactory(handler), options ?? On, new MemoryCache(new MemoryCacheOptions()),
            NullLogger<OpenMeteoApiClient>.Instance);

    [Fact]
    public async Task Forecast_ReadsEveryHour_AndAsksForTheRoundedSpotOnly()
    {
        var handler = new FakeHttpHandler(Answer);

        var forecast = await Client(handler).GetForecastAsync(52.376543, 4.897654, TestContext.Current.CancellationToken);

        Assert.Equal(
            "https://api.open-meteo.com/v1/forecast?latitude=52.38&longitude=4.9" +
            "&hourly=temperature_2m,precipitation,precipitation_probability&forecast_days=7&timeformat=unixtime&timezone=GMT",
            handler.RequestUris.Single());
        Assert.Equal(3, forecast!.Hours.Count);
        var first = forecast.Hours[0];
        Assert.Equal(new DateTime(2025, 12, 22, 0, 0, 0, DateTimeKind.Utc), first.StartsAt);
        Assert.Equal(-1.4, first.TemperatureC);
        Assert.Equal(55, forecast.Hours[1].PrecipitationProbability);
        Assert.Null(forecast.Hours[2].TemperatureC);
    }

    [Fact]
    public async Task HourAt_FindsTheHourAMomentFallsIn()
    {
        var forecast = await Client(new FakeHttpHandler(Answer)).GetForecastAsync(52.38, 4.9, TestContext.Current.CancellationToken);

        Assert.Equal(-0.6, forecast!.HourAt(new DateTime(2025, 12, 22, 1, 59, 0, DateTimeKind.Utc))?.TemperatureC);
        Assert.Null(forecast.HourAt(new DateTime(2025, 12, 22, 3, 0, 0, DateTimeKind.Utc)));
    }

    [Fact]
    public async Task TheSameSpot_IsAskedOnceAnHour()
    {
        var handler = new FakeHttpHandler(Answer);
        var client = Client(handler);

        await client.GetForecastAsync(52.376, 4.897, TestContext.Current.CancellationToken);
        await client.GetForecastAsync(52.384, 4.903, TestContext.Current.CancellationToken);

        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task Off_SendsNothing()
    {
        var handler = new FakeHttpHandler(Answer);

        var forecast = await Client(handler, new WeatherOptions()).GetForecastAsync(52.38, 4.9, TestContext.Current.CancellationToken);

        Assert.Null(forecast);
        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public async Task AnError_IsNoForecast_AndIsNotAskedAgainAtOnce()
    {
        var handler = new FakeHttpHandler("""{"error":true,"reason":"Too many requests"}""", HttpStatusCode.TooManyRequests);
        var client = Client(handler);

        Assert.Null(await client.GetForecastAsync(52.38, 4.9, TestContext.Current.CancellationToken));
        Assert.Null(await client.GetForecastAsync(52.38, 4.9, TestContext.Current.CancellationToken));
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task AnAnswerWithoutHours_IsNoForecast()
    {
        var forecast = await Client(new FakeHttpHandler("""{"latitude":52.38}""")).GetForecastAsync(52.38, 4.9, TestContext.Current.CancellationToken);

        Assert.Null(forecast);
    }

    [Fact]
    public async Task ASelfHostedUrl_IsAskedInstead()
    {
        var handler = new FakeHttpHandler(Answer);
        var options = WeatherOptions.From(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Weather:Enabled"] = "true",
            ["Weather:BaseUrl"] = "http://meteo.lan:8080/",
        }).Build());

        await Client(handler, options).GetForecastAsync(52.38, 4.9, TestContext.Current.CancellationToken);

        Assert.StartsWith("http://meteo.lan:8080/v1/forecast?", handler.RequestUris.Single());
    }

    [Fact]
    public void Options_AreOffUnlessSwitchedOn()
    {
        var options = WeatherOptions.From(new ConfigurationBuilder().Build());

        Assert.False(options.Enabled);
        Assert.Equal(WeatherOptions.PublicBaseUrl, options.BaseUrl);
    }
}
