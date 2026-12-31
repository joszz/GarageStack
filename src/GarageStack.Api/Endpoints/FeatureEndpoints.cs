using GarageStack.Api.Services;

namespace GarageStack.Api.Endpoints;

/// <summary>
/// Which optional parts this deployment has switched on, for the browser to leave out what it
/// cannot offer. Only the switches the browser acts on; the diagnostics download has them all.
/// </summary>
public static class FeatureEndpoints
{
    public static IEndpointRouteBuilder MapFeatureEndpoints(this IEndpointRouteBuilder app)
    {
        // Deployment configuration, fixed for the process lifetime.
        var features = app.ServiceProvider.GetRequiredService<DiagnosticsFeatures>();
        var answer = new FeaturesDto(
            Rdw: features.Switches[DiagnosticsFeatures.Rdw],
            Weather: features.Switches[DiagnosticsFeatures.Weather]);

        app.MapGet("/api/features", () => Results.Ok(answer))
            .WithTags("Features")
            .Produces<FeaturesDto>()
            .WithSummary("Which optional parts are switched on, so an app can leave out what this deployment does not offer")
            .RequireAuthorization();

        return app;
    }
}

/// <param name="Rdw">Looks the car's Dutch plate up at the RDW (RDW_ENABLED).</param>
/// <param name="Weather">Fetches the weather forecast (WEATHER_ENABLED).</param>
public sealed record FeaturesDto(bool Rdw, bool Weather);
