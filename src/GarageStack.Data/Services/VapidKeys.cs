using GarageStack.Core.Configuration;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GarageStack.Data.Services;

/// <summary>
/// The Web Push identity in use: the deployment's own keys when it sets both, otherwise the pair
/// GarageStack made and keeps in the database. So push works without anyone making keys, and an
/// installation that set its own before keeps them, and with them its subscribed browsers.
/// </summary>
public sealed class VapidKeys(
    VapidOptions configured, IServiceScopeFactory scopes, TimeProvider time, ILogger<VapidKeys> logger)
{
    private VapidOptions? _kept;

    /// <summary>Whether this process has keys to sign with, as far as it has looked.</summary>
    public bool IsReady => configured.IsConfigured || _kept is not null;

    /// <summary>The keys, or null when none are set and none were made yet.</summary>
    public async Task<VapidOptions?> GetAsync(CancellationToken ct)
    {
        if (configured.IsConfigured) return configured;
        if (_kept is not null) return _kept;

        using var scope = scopes.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IPushKeyRepository>().GetAsync(ct) is { } pair
            ? Keep(pair)
            : null;
    }

    /// <summary>
    /// Makes the pair when the deployment sets none and there is none yet. The API does, once its
    /// database is up to date; the Worker only reads it. Without it only push is missing, so a
    /// failure is logged and the API starts all the same.
    /// </summary>
    public async Task EnsureAsync(CancellationToken ct)
    {
        if (configured.IsConfigured) return;
        if (!string.IsNullOrWhiteSpace(configured.PublicKey) || !string.IsNullOrWhiteSpace(configured.PrivateKey))
            logger.LogWarning("Only one of VAPID_PUBLIC_KEY and VAPID_PRIVATE_KEY is set; push notifications use GarageStack's own keys instead");

        try
        {
            if (await GetAsync(ct) is not null) return;

            using var scope = scopes.CreateScope();
            Keep(await scope.ServiceProvider.GetRequiredService<IPushKeyRepository>()
                .AddIfNoneAsync(PushKeyPair.Create(time.GetUtcNow().UtcDateTime), ct));
            logger.LogInformation("Made the keys for push notifications; they are kept in the database");
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Could not make the keys for push notifications; push stays off until the next start");
        }
    }

    private VapidOptions Keep(PushKeyPair pair) =>
        _kept = new() { PublicKey = pair.PublicKey, PrivateKey = pair.PrivateKey, Subject = configured.Subject };
}
