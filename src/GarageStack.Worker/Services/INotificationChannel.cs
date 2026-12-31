using GarageStack.Core.Models;

namespace GarageStack.Worker.Services;

/// <summary>A notification on its way out of the app.</summary>
/// <param name="EventId">Its own id, the same in every channel and on every retry.</param>
/// <param name="Title">Its title.</param>
/// <param name="Body">Its text.</param>
/// <param name="Category">Its type (<see cref="NotificationCategories"/>).</param>
/// <param name="VehicleId">The car it is about, or null for the account.</param>
/// <param name="RaisedAt">When it was raised.</param>
/// <param name="UnreadCount">How many are unread with it, or null when the bell's list could not be reached.</param>
/// <param name="TimeToLive">How long it is worth delivering, or null for the channel's own idea of that.</param>
public sealed record OutgoingNotification(
    Guid EventId, string Title, string Body, string? Category, int? VehicleId, DateTimeOffset RaisedAt,
    int? UnreadCount, TimeSpan? TimeToLive);

/// <summary>
/// A way out for notifications, next to the app's own bell. <see cref="PushSenderService"/> hands
/// each one to every channel; a channel that is not set up does nothing with it, and one that can
/// be slow puts it in a queue of its own rather than keep the others waiting.
/// </summary>
public interface INotificationChannel
{
    Task DeliverAsync(OutgoingNotification notification, CancellationToken ct);
}
