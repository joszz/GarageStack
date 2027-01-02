using System.Collections.Concurrent;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data.Services;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;
using Microsoft.Extensions.Localization;
using ModelPushSubscription = GarageStack.Core.Models.PushSubscription;
using WebPushSubscription = Lib.Net.Http.WebPush.PushSubscription;

namespace GarageStack.Worker.Services;

/// <summary>
/// Sends notifications to every browser that asked for them (Web Push). Does nothing while there
/// are no keys to sign them with (<see cref="VapidKeys"/>): the API makes them when it first starts.
/// </summary>
public sealed class WebPushChannel : INotificationChannel, IDisposable
{
    private const int MaxConcurrentDeliveries = 10;

    private readonly ILogger<WebPushChannel> _logger;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly HttpClient _httpClient;
    private readonly VapidKeys _vapid;
    private PushServiceClient? _pushClient;
    private readonly IStringLocalizer<NotificationStrings> _strings;

    public WebPushChannel(
        ILogger<WebPushChannel> logger,
        IServiceScopeFactory scopeFactory,
        VapidKeys vapid,
        IHttpClientFactory httpClientFactory,
        IStringLocalizer<NotificationStrings> strings)
    {
        _logger = logger;
        _strings = strings;
        _scopeFactory = scopeFactory;
        _vapid = vapid;
        _httpClient = httpClientFactory.CreateClient(nameof(WebPushChannel));
    }

    // Made with the first push rather than at the start: on a new install the Worker can be up
    // before the API has made the keys.
    private async Task<PushServiceClient?> ClientAsync(CancellationToken ct)
    {
        if (_pushClient is not null) return _pushClient;
        if (await _vapid.GetAsync(ct) is not { IsConfigured: true } keys) return null;
        return _pushClient = new PushServiceClient(_httpClient)
        {
            DefaultAuthentication = new VapidAuthentication(keys.PublicKey, keys.PrivateKey) { Subject = keys.Subject },
        };
    }

    /// <summary>
    /// The push title with the car in front ("MG4 · Engine started") when the account has more
    /// than one car, named as the app names it (frontend/src/utils/vehicleLabels.ts): the user's own
    /// name for it or else its model, with the end of the VIN when another car shares that. Unchanged
    /// with one car.
    /// </summary>
    internal static string TitleWithCar(string title, IReadOnlyList<Vehicle> vehicles, int? vehicleId)
    {
        if (vehicles.Count < 2 || vehicles.FirstOrDefault(v => v.Id == vehicleId) is not { } car) return title;
        var name = car.DisplayName;
        var shared = name != car.Vin && vehicles.Count(v => v.DisplayName == name) > 1;
        var label = shared ? $"{name} (…{car.Vin[^Math.Min(6, car.Vin.Length)..]})" : name;
        return $"{label} · {title}";
    }

    /// <summary>How long a push service holds a message for an offline device, unless the caller asks for less.</summary>
    internal static readonly TimeSpan DefaultTimeToLive = TimeSpan.FromHours(1);

    public async Task DeliverAsync(OutgoingNotification notification, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var subscriptionRepository = scope.ServiceProvider.GetRequiredService<IPushSubscriptionRepository>();
        // Each device switched its own types off, for every car or for one. The in-app record above
        // is shared and kept regardless; only the push to a device that does not want this type
        // for this car is left out.
        var subscriptions = (await subscriptionRepository.ListAsync(ct))
            .Where(s => NotificationCategories.IsWanted(
                notification.Category, s.ExcludedCategories, s.IncludedCategories, s.ExcludedCategoriesFor(notification.VehicleId)))
            .ToList();
        if (subscriptions.Count == 0) return;
        if (await ClientAsync(ct) is not { } pushClient)
        {
            _logger.LogWarning("There are no keys for push notifications yet; restart the API to have them made");
            return;
        }

        // Only re-queried if persistence above failed before it could compute this itself.
        var unreadCount = notification.UnreadCount
            ?? await scope.ServiceProvider.GetRequiredService<INotificationRepository>().CountUnreadAsync(ct);
        // The service worker (frontend/src/sw.ts) shows it; it picks the icon itself from the
        // app's own assets. Buttons on the notification need the car they act on, and with more
        // than one car on the account the title says which car it is about.
        var vehicles = notification.VehicleId is null
            ? []
            : await scope.ServiceProvider.GetRequiredService<IVehicleRepository>().GetAllAsync(ct);
        var vin = NotificationActions.For(notification.Category).Count > 0
            ? vehicles.FirstOrDefault(v => v.Id == notification.VehicleId)?.Vin
            : null;
        var pushTitle = TitleWithCar(notification.Title, vehicles, notification.VehicleId);
        var webPushPayload = PushPayload.Serialize(PushPayload.For(pushTitle, notification.Body, notification.Category, unreadCount, vin, _strings));
        var message = new PushMessage(webPushPayload) { TimeToLive = (int)(notification.TimeToLive ?? DefaultTimeToLive).TotalSeconds };
        var dead = new ConcurrentBag<ModelPushSubscription>();

        // Deliver concurrently (bounded) so one slow/unreachable subscriber can't delay
        // delivery to everyone else; a single push endpoint request can take several
        // seconds if that push service is degraded.
        using var throttle = new SemaphoreSlim(MaxConcurrentDeliveries);
        await Task.WhenAll(subscriptions.Select(async sub =>
        {
            await throttle.WaitAsync(ct);
            try
            {
                var pushSub = new WebPushSubscription();
                pushSub.Endpoint = sub.Endpoint;
                pushSub.SetKey(PushEncryptionKeyName.P256DH, sub.P256DhKey);
                pushSub.SetKey(PushEncryptionKeyName.Auth, sub.AuthKey);

                try
                {
                    await pushClient.RequestPushMessageDeliveryAsync(pushSub, message, ct);
                }
                catch (PushServiceClientException ex) when (
                    ex.StatusCode == System.Net.HttpStatusCode.Gone ||
                    ex.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    dead.Add(sub);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to send push through {PushService}", LogRedaction.UrlHost(sub.Endpoint));
                }
            }
            finally
            {
                throttle.Release();
            }
        }));

        // The push service said these subscriptions are gone for good.
        if (dead.Count > 0)
            await subscriptionRepository.RemoveAsync([.. dead.Select(d => d.Endpoint).Distinct()], ct);
    }

    public void Dispose() => _httpClient.Dispose();
}
