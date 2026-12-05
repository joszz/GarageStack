namespace GarageStack.Core.Interfaces;

/// <summary>
/// Delivers a notification to every subscribed browser (Web Push/VAPID) and persists an
/// <c>AppNotification</c> row so it also appears in the in-app bell, regardless of whether
/// push is configured or delivery succeeds. The <c>category</c> argument is used by callers'
/// own cooldown logic (see <c>NotificationCooldownGate</c>) to dedupe repeated alerts for the
/// same condition; <c>vehicleId</c> scopes an alert to one vehicle.
/// </summary>
public interface IPushSender
{
    /// <param name="title">The notification's title.</param>
    /// <param name="body">Its text.</param>
    /// <param name="ct">Cancels the delivery.</param>
    /// <param name="category">Its type (NotificationCategories), which devices can switch off.</param>
    /// <param name="vehicleId">The car it is about, or null for the account.</param>
    /// <param name="timeToLive">
    /// How long a push service may hold the message for a device that is offline; an hour when
    /// left out. A notice that is worthless once its moment passed asks for less.
    /// </param>
    Task SendToAllAsync(
        string title, string body, CancellationToken ct = default, string? category = null, int? vehicleId = null,
        TimeSpan? timeToLive = null);
}
