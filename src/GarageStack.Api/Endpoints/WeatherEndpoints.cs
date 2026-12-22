using GarageStack.Core.Configuration;

namespace GarageStack.Api.Endpoints;

/// <summary>Whether this deployment fetches the weather forecast, for the notification types it offers.</summary>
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

        return app;
    }
}

/// <summary>Whether the deployment fetches the forecast for where the car is parked.</summary>
public sealed record WeatherStatus(bool Enabled);
