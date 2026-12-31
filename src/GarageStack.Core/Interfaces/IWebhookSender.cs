using GarageStack.Core.Models;

namespace GarageStack.Core.Interfaces;

/// <summary>Sends one webhook, once. Whoever calls it decides on trying again.</summary>
public interface IWebhookSender
{
    /// <summary>Never throws for a delivery that failed; only when <paramref name="ct"/> is cancelled.</summary>
    Task<WebhookResult> SendAsync(Webhook webhook, WebhookPayload payload, CancellationToken ct = default);
}
