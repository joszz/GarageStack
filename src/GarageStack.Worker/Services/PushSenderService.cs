using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Extensions;

namespace GarageStack.Worker.Services;

/// <summary>
/// Puts a notification in the app's bell and hands it to every other way out there is: Web Push and
/// the webhooks.
/// </summary>
public sealed class PushSenderService(
    ILogger<PushSenderService> logger,
    IServiceScopeFactory scopeFactory,
    IEnumerable<INotificationChannel> channels,
    TimeProvider clock) : IPushSender
{
    public async Task SendToAllAsync(
        string title, string body, CancellationToken ct = default, string? category = null, int? vehicleId = null,
        TimeSpan? timeToLive = null)
    {
        var raisedAt = clock.GetUtcNow();
        int? unreadCount = null;

        // Always persist so the in-app bell works regardless of push configuration
        try
        {
            using var recordScope = scopeFactory.CreateScope();
            var notifications = recordScope.ServiceProvider.GetRequiredService<INotificationRepository>();
            var record = new AppNotification
            {
                Title = title,
                Body = body,
                CreatedAt = raisedAt.UtcDateTime,
                Category = category,
                VehicleId = vehicleId,
            };
            await notifications.AddAsync(record, ct);
            unreadCount = await notifications.CountUnreadAsync(ct);

            // Signal the API process via PostgreSQL so connected browser clients get
            // an immediate notificationReceived push without polling.
            var payload = NotificationCreatedPayload.From(record, unreadCount);
            var db = recordScope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.NotifyAsync(PgChannels.NotificationCreated, payload.ToJson(), ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to persist notification record, delivery will still proceed");
        }

        var notification = new OutgoingNotification(
            Guid.NewGuid(), title, body, category, vehicleId, raisedAt, unreadCount, timeToLive);
        await Task.WhenAll(channels.Select(channel => DeliverAsync(channel, notification, ct)));
    }

    // One channel in trouble must not keep a notification from the others.
    private async Task DeliverAsync(INotificationChannel channel, OutgoingNotification notification, CancellationToken ct)
    {
        try
        {
            await channel.DeliverAsync(notification, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "{Channel} could not deliver a notification", channel.GetType().Name);
        }
    }
}
