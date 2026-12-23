using GarageStack.Core.Configuration;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;

namespace GarageStack.Api.Endpoints;

/// <summary>
/// Whether this deployment fetches the weather forecast, for the notification types it offers, and
/// the coming week's where a car is parked, for the planner.
/// </summary>
public static class WeatherEndpoints
{
    public static IEndpointRouteBuilder MapWeatherEndpoints(this IEndpointRouteBuilder app)
    {
        var options = app.ServiceProvider.GetRequiredService<WeatherOptions>();

        app.MapGet("/api/weather", () => Results.Ok(new WeatherStatus(options.Enabled)))
            .WithTags("Weather")
            .Produces<WeatherStatus>()
            .WithSummary("Whether the weather forecast is switched on (WEATHER_ENABLED), which the rain and frost notifications need")
            .RequireAuthorization();

        // The clock, not request input.
        var clock = app.ServiceProvider.GetRequiredService<TimeProvider>();
        app.MapGet("/api/vehicles/{vin}/weather", async (
            HttpContext httpContext, string? timeZone, ITelemetryRepository telemetry, IWeatherClient weather, CancellationToken ct) =>
        {
            if (!DateRange.TryFindZone(timeZone, TimeZoneInfo.Utc, out var zone))
                return ApiProblems.BadRequest(VehicleEndpoints.UnknownTimeZone);

            // Off, no fix yet, or no answer from the forecast: no days, which is all the page needs to know.
            if (!weather.Enabled
                || await telemetry.GetLatestPositionAsync(httpContext.ResolvedVehicle().Id, ct) is not { } spot
                || await weather.GetForecastAsync(spot.Latitude, spot.Longitude, ct) is not { } forecast)
                return Results.Ok(Array.Empty<WeatherDay>());

            return Results.Ok(WeatherDays.From(forecast, zone, clock.GetUtcNow().UtcDateTime));
        })
            .WithTags("Weather")
            .Produces<WeatherDay[]>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithSummary("The forecast for the coming week where the car last was, one row per local day")
            .WithDescription("Days run from midnight to midnight in timeZone (UTC when left out). Empty while the forecast is switched off (WEATHER_ENABLED), before the car's first GPS fix, or when the forecast could not be fetched.")
            .RequireAuthorization()
            .ResolvesVehicle();

        return app;
    }
}

/// <summary>Whether the deployment fetches the forecast for where the car is parked.</summary>
public sealed record WeatherStatus(bool Enabled);
