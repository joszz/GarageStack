namespace GarageStack.Core.Models;

/// <summary>
/// An address GarageStack sends its notifications to, for Home Assistant, Node-RED, n8n or a script
/// of one's own. It belongs to the installation and not to an account, as the notifications do.
/// </summary>
public class Webhook
{
    public int Id { get; set; }

    /// <summary>What the person who added it called it.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Where it goes, http or https. The address often holds a key of its own (Home Assistant's
    /// does), so it is never logged whole (<see cref="Helpers.LogRedaction.UrlOrigin"/>).
    /// </summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>What each delivery is signed with (<see cref="Helpers.WebhookSignature"/>).</summary>
    public string Secret { get; set; } = string.Empty;

    /// <summary>
    /// The types it is sent (<see cref="NotificationCategories.Groups"/>). Empty sends every type,
    /// those a later version adds included.
    /// </summary>
    public List<string> Categories { get; set; } = [];

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>When it was last tried, null until the first notification or test.</summary>
    public DateTime? LastAttemptAt { get; set; }

    /// <summary>Whether that arrived.</summary>
    public bool LastDelivered { get; set; }

    /// <summary>What the address answered then, null when it did not answer.</summary>
    public int? LastStatusCode { get; set; }

    /// <summary>Keeps how a delivery went, for the settings to show.</summary>
    public void Note(WebhookResult result, DateTime at)
    {
        LastAttemptAt = at;
        LastDelivered = result.Delivered;
        LastStatusCode = result.StatusCode;
    }

    /// <summary>Whether a notification of this category goes to it.</summary>
    public bool Wants(string? category) =>
        Categories.Count == 0
        || (NotificationCategories.GroupOf(category) is { } group && Categories.Contains(group));
}

public static class WebhookLimits
{
    public const int NameMaxLength = 100;
    public const int UrlMaxLength = 2000;

    /// <summary>"whsec_" and 32 random bytes in base64url.</summary>
    public const int SecretLength = 49;

    /// <summary>More than a home has receivers; a bound on what one notification sets off.</summary>
    public const int MaxCount = 10;
}
