using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Api.Endpoints;

/// <summary>
/// The addresses notifications are sent to. They belong to the installation, as the notifications
/// do, so everyone who can sign in manages the same list. An API token cannot: an address often
/// holds a key of its own.
/// </summary>
public static class WebhookEndpoints
{
    internal const string Path = "/api/webhooks";

    public static IEndpointRouteBuilder MapWebhookEndpoints(this IEndpointRouteBuilder app)
    {
        // The clock, not request input.
        var clock = app.ServiceProvider.GetRequiredService<TimeProvider>();
        var group = app.MapGroup(Path).WithTags("Webhooks").RequireAuthorization();

        group.MapGet("/", async (IWebhookRepository webhooks, CancellationToken ct) =>
            Results.Ok((await webhooks.ListAsync(ct)).Select(ToDto)))
        .Produces<WebhookDto[]>()
        .WithSummary("List the webhooks and how the last delivery to each went, without their secrets");

        group.MapPost("/", async (WebhookRequest req, IWebhookRepository webhooks, CancellationToken ct) =>
        {
            if (Validate(req) is { } error) return ApiProblems.BadRequest(error);
            if (await webhooks.CountAsync(ct) >= WebhookLimits.MaxCount)
                return ApiProblems.BadRequest("webhook.tooMany", $"There can be {WebhookLimits.MaxCount} webhooks; delete one first");

            var webhook = new Webhook { Secret = WebhookSignature.NewSecret(), CreatedAt = clock.GetUtcNow().UtcDateTime };
            Apply(req, webhook);
            var saved = await webhooks.AddAsync(webhook, ct);
            return Results.Ok(new CreatedWebhookDto(ToDto(saved), saved.Secret));
        })
        .Produces<CreatedWebhookDto>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("Add a webhook; the response is the only time its secret is shown")
        .WithDescription("Every notification of the chosen types is posted to the address as JSON, signed with the secret. An empty list of categories sends every type. The address may be on the local network.");

        group.MapPut("/{id:int}", async (int id, WebhookRequest req, IWebhookRepository webhooks, CancellationToken ct) =>
        {
            if (Validate(req) is { } error) return ApiProblems.BadRequest(error);
            var webhook = await webhooks.UpdateAsync(id, w => Apply(req, w), ct);
            return webhook is null ? Results.NotFound() : Results.Ok(ToDto(webhook));
        })
        .Produces<WebhookDto>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Change a webhook; its secret stays");

        group.MapDelete("/{id:int}", async (int id, IWebhookRepository webhooks, CancellationToken ct) =>
            await webhooks.DeleteAsync(id, ct) ? Results.NoContent() : Results.NotFound())
        .Produces(StatusCodes.Status204NoContent)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Delete a webhook: nothing is sent to it any more");

        group.MapPost("/{id:int}/test", async (
            int id, IWebhookRepository webhooks, IWebhookSender sender, CancellationToken ct) =>
        {
            if (await webhooks.FindAsync(id, ct) is not { } webhook) return Results.NotFound();

            var now = clock.GetUtcNow();
            var payload = WebhookPayload.For(
                Guid.NewGuid(), "GarageStack", "This is a test", WebhookPayload.TestCategory, vehicle: null, now);
            var result = await sender.SendAsync(webhook, payload, ct);
            var updated = await webhooks.UpdateAsync(id, w => w.Note(result, now.UtcDateTime), ct);
            return updated is null ? Results.NotFound() : Results.Ok(ToDto(updated));
        })
        .Produces<WebhookDto>()
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Send a test to a webhook, once, and answer how it went");

        return app;
    }

    internal static ValidationError? Validate(WebhookRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Name))
            return new("webhook.nameRequired", "Give the webhook a name, to know it by later");
        if (req.Name.Trim().Length > WebhookLimits.NameMaxLength)
            return new("webhook.nameTooLong", $"Name must be {WebhookLimits.NameMaxLength} characters or fewer");
        var url = req.Url?.Trim() ?? "";
        if (url.Length > WebhookLimits.UrlMaxLength)
            return new("webhook.urlTooLong", $"The address must be {WebhookLimits.UrlMaxLength} characters or fewer");
        // A name and password in front of the host would not be sent, so the address would not work as entered.
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || uri.UserInfo.Length > 0)
            return new("webhook.urlInvalid", "The address must start with http:// or https://, without a name and password in it");
        if (req.Categories?.All(NotificationCategories.Groups.Contains) == false)
            return new("webhook.unknownCategory", "There is no such type of notification");
        return null;
    }

    private static void Apply(WebhookRequest req, Webhook webhook)
    {
        webhook.Name = req.Name!.Trim();
        webhook.Url = req.Url!.Trim();
        webhook.Categories = [.. (req.Categories ?? []).Distinct()];
    }

    private static WebhookDto ToDto(Webhook w) =>
        new(w.Id, w.Name, w.Url, w.Categories, w.CreatedAt,
            w.LastAttemptAt is { } at ? new WebhookDeliveryDto(at, w.LastDelivered, w.LastStatusCode) : null);
}

/// <param name="Name">What to know it by, 100 characters at most.</param>
/// <param name="Url">Where to send to, http or https.</param>
/// <param name="Categories">The types to send, by the id the notification settings use; empty or left out for every type.</param>
public record WebhookRequest(string? Name, string? Url, IReadOnlyList<string>? Categories);

/// <param name="Id">Its id.</param>
/// <param name="Name">What it is called.</param>
/// <param name="Url">Where it is sent.</param>
/// <param name="Categories">The types it is sent; empty for every type.</param>
/// <param name="CreatedAt">When it was added (UTC).</param>
/// <param name="LastDelivery">How the last try went, null until there is one.</param>
public record WebhookDto(
    int Id, string Name, string Url, IReadOnlyList<string> Categories, DateTime CreatedAt, WebhookDeliveryDto? LastDelivery);

/// <param name="At">When it was tried (UTC).</param>
/// <param name="Delivered">Whether the address took it.</param>
/// <param name="StatusCode">What it answered, null when it did not answer in time or could not be reached.</param>
public record WebhookDeliveryDto(DateTime At, bool Delivered, int? StatusCode);

/// <summary>A webhook just added: <paramref name="Secret"/> is shown this once and never again.</summary>
public record CreatedWebhookDto(WebhookDto Webhook, string Secret);
