using System.Collections.Concurrent;
using System.Threading.Channels;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Worker.Services;

/// <summary>
/// Sends notifications to the webhooks added in the settings. The notification only joins a queue,
/// so an address that does not answer holds up neither the push messages nor whatever raised the
/// notification. Every webhook is tried on its own, a few times over some minutes. What is still
/// waiting when the Worker stops is not sent.
/// </summary>
public sealed class WebhookChannel(
    IServiceScopeFactory scopeFactory,
    IWebhookSender sender,
    TimeProvider clock,
    ILogger<WebhookChannel> logger) : BackgroundService, INotificationChannel
{
    /// <summary>How long after each failed try the next one follows; then it is given up.</summary>
    internal static readonly IReadOnlyList<TimeSpan> RetryDelays =
        [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(3)];

    /// <summary>Deliveries going on at once, waits between tries included: past it, the queue waits.</summary>
    private const int MaxUnderWay = 50;

    // A day of an address being down should not fill the memory: past this, the oldest are dropped.
    private readonly Channel<OutgoingNotification> _queue = Channel.CreateBounded<OutgoingNotification>(
        new BoundedChannelOptions(200) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    public Task DeliverAsync(OutgoingNotification notification, CancellationToken ct)
    {
        _queue.Writer.TryWrite(notification);
        return Task.CompletedTask;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var underWay = new SemaphoreSlim(MaxUnderWay);
        var deliveries = new ConcurrentDictionary<Task, byte>();
        try
        {
            await foreach (var notification in _queue.Reader.ReadAllAsync(stoppingToken))
            {
                foreach (var (webhook, payload) in await PrepareAsync(notification, stoppingToken))
                {
                    await underWay.WaitAsync(stoppingToken);
                    var delivery = DeliverToAsync(webhook, payload, underWay, stoppingToken);
                    deliveries.TryAdd(delivery, 0);
                    _ = delivery.ContinueWith(done => deliveries.TryRemove(done, out _), TaskScheduler.Default);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Stopping: the deliveries below hear it too.
        }
        await Task.WhenAll(deliveries.Keys);
    }

    /// <summary>The webhooks that want it, each with what it is sent. A database in trouble loses the one notification, not the queue.</summary>
    private async Task<IReadOnlyList<(Webhook, WebhookPayload)>> PrepareAsync(OutgoingNotification notification, CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var webhooks = (await scope.ServiceProvider.GetRequiredService<IWebhookRepository>().ListAsync(ct))
                .Where(w => w.Wants(notification.Category))
                .ToList();
            if (webhooks.Count == 0) return [];

            var vehicle = notification.VehicleId is not { } id
                ? null
                : (await scope.ServiceProvider.GetRequiredService<IVehicleRepository>().GetAllAsync(ct)).FirstOrDefault(v => v.Id == id);
            var payload = WebhookPayload.For(
                notification.EventId, notification.Title, notification.Body, notification.Category, vehicle, notification.RaisedAt);
            return [.. webhooks.Select(webhook => (webhook, payload))];
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Could not read the webhooks for a notification; it is not sent to them");
            return [];
        }
    }

    private async Task DeliverToAsync(Webhook webhook, WebhookPayload payload, SemaphoreSlim underWay, CancellationToken ct)
    {
        try
        {
            var result = await sender.SendAsync(webhook, payload, ct);
            foreach (var delay in RetryDelays)
            {
                if (!result.WorthRetrying) break;
                await Task.Delay(delay, clock, ct);
                result = await sender.SendAsync(webhook, payload, ct);
            }

            if (!result.Delivered)
                logger.LogWarning("Webhook {WebhookId} did not take a notification and is not tried again for it", webhook.Id);
            using var scope = scopeFactory.CreateScope();
            await scope.ServiceProvider.GetRequiredService<IWebhookRepository>()
                .UpdateAsync(webhook.Id, w => w.Note(result, clock.GetUtcNow().UtcDateTime), ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Stopping.
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not note how webhook {WebhookId} went", webhook.Id);
        }
        finally
        {
            underWay.Release();
        }
    }
}
