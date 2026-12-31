using System.Text.Json;

namespace GarageStack.Core.Models;

/// <summary>
/// What a webhook receives, as JSON. Its fields are a promise to whoever wrote the other end: they
/// are added to, never renamed or removed.
/// </summary>
/// <param name="Id">This event's own id. A retry has the same one, so a receiver can skip what it has seen.</param>
/// <param name="Category">The exact type, such as "maintenance-overdue-3"; "test" for a test.</param>
/// <param name="Group">The type as the settings list it, such as "maintenance"; null when it has none.</param>
/// <param name="Title">The notification's title, in the server's notification language.</param>
/// <param name="Body">Its text.</param>
/// <param name="Vin">The car it is about, or null for one about the account.</param>
/// <param name="Car">That car's name, as the app shows it.</param>
/// <param name="Time">When it was raised (UTC).</param>
public record WebhookPayload(
    Guid Id, string? Category, string? Group, string Title, string Body, string? Vin, string? Car, DateTimeOffset Time)
{
    public const string TestCategory = "test";

    public static WebhookPayload For(
        Guid id, string title, string body, string? category, Vehicle? vehicle, DateTimeOffset time) =>
        new(id, category, NotificationCategories.GroupOf(category), title, body, vehicle?.Vin, vehicle?.DisplayName, time);

    public string ToJson() => JsonSerializer.Serialize(this, JsonSerializerOptions.Web);
}

/// <summary>How one delivery went.</summary>
/// <param name="Delivered">Whether the address took it: any answer in the 200s.</param>
/// <param name="StatusCode">What it answered, null when it did not in time or could not be reached.</param>
public record WebhookResult(bool Delivered, int? StatusCode)
{
    /// <summary>
    /// Whether it is worth trying again: no answer, a server in trouble, or one asking for a pause.
    /// Any other refusal says the same the next time.
    /// </summary>
    public bool WorthRetrying => !Delivered && StatusCode is null or >= 500 or 408 or 429;
}
