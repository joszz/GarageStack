using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Data.Demo;

/// <summary>Demo mode's webhooks: every one arrives, and nothing leaves the machine.</summary>
public class DemoWebhookSender : IWebhookSender
{
    public Task<WebhookResult> SendAsync(Webhook webhook, WebhookPayload payload, CancellationToken ct = default) =>
        Task.FromResult(new WebhookResult(true, 200));
}
