using System.Globalization;
using System.Text;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.Extensions.Logging;

namespace GarageStack.Data.Services;

/// <summary>
/// Posts a notification to a webhook's address, signed. It follows no redirect, since that would
/// hand the notification to an address nobody entered, and it reads nothing of the answer but its
/// status. A local address is fine: that is where most receivers are.
/// </summary>
public class WebhookSender(IHttpClientFactory httpClientFactory, TimeProvider clock, ILogger<WebhookSender> logger)
    : IWebhookSender
{
    public const string HttpClientName = "Webhooks";

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public async Task<WebhookResult> SendAsync(Webhook webhook, WebhookPayload payload, CancellationToken ct = default)
    {
        var address = LogRedaction.UrlOrigin(webhook.Url);
        try
        {
            var body = payload.ToJson();
            var sentAt = clock.GetUtcNow().ToUnixTimeSeconds();
            using var request = new HttpRequestMessage(HttpMethod.Post, webhook.Url)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
            request.Headers.Add(WebhookSignature.EventHeader, payload.Id.ToString());
            request.Headers.Add(WebhookSignature.TimestampHeader, sentAt.ToString(CultureInfo.InvariantCulture));
            request.Headers.Add(WebhookSignature.SignatureHeader, WebhookSignature.Of(webhook.Secret, sentAt, body));

            using var client = httpClientFactory.CreateClient(HttpClientName);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
                logger.LogWarning("Webhook {WebhookId} at {Address} answered {StatusCode}", webhook.Id, address, (int)response.StatusCode);
            return new WebhookResult(response.IsSuccessStatusCode, (int)response.StatusCode);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // The type and not the exception: its message can hold the whole address.
            logger.LogWarning("Webhook {WebhookId} at {Address} could not be reached ({Failure})", webhook.Id, address, ex.GetType().Name);
            return new WebhookResult(false, null);
        }
    }
}
