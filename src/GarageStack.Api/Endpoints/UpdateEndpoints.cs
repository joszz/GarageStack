using GarageStack.Api.Services;

namespace GarageStack.Api.Endpoints;

/// <summary>Whether a newer GarageStack release is out, for the menu, and what is in it, for its dialog.</summary>
public static class UpdateEndpoints
{
    public static IEndpointRouteBuilder MapUpdateEndpoints(this IEndpointRouteBuilder app)
    {
        var updates = app.ServiceProvider.GetRequiredService<UpdateCheckService>();

        // Signed in only: an anonymous visitor has no use for the version this install runs.
        var group = app.MapGroup("/api/updates")
            .WithTags("Updates")
            .RequireAuthorization();

        group.MapGet("", () => Results.Ok(updates.Latest))
            .Produces<UpdateInfo>()
            .WithSummary("Whether a newer GarageStack release is available");

        // Apart from the answer above, which every page load asks for: the notes are only read in the dialog.
        group.MapGet("/releases", () => Results.Ok(updates.Overview))
            .Produces<UpdateOverview>()
            .WithSummary("What changed in every release newer than the installed one, in that one and in a few before it")
            .WithDescription("From the daily check, so it asks GitHub nothing. The notes leave out documentation, internal changes, dependencies and pull request numbers. Their text keeps Markdown's inline marks: bold, code and links.");

        group.MapPost("/check", async (CancellationToken ct) => Results.Ok(await updates.CheckNowAsync(ct)))
            .Produces<UpdateOverview>()
            .WithSummary("Ask GitHub for the latest releases now, instead of waiting for the daily check")
            .WithDescription("Asks nothing when UPDATE_CHECK_ENABLED is false, when this build carries no version, or when GitHub was asked less than two minutes ago; it then answers with what is known. checkFailed says that GitHub did not answer.");

        return app;
    }
}
