using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Extensions;
using GarageStack.Worker.Mqtt;

namespace GarageStack.Worker.Services;

/// <summary>
/// Says the Worker is alive, in two ways. A file the Docker healthcheck reads, touched only while
/// the Worker is subscribed to the broker and reaches the database, so a Worker that lost either
/// shows unhealthy instead of merely running. And a notification the API's health check hears,
/// so one URL speaks for the whole stack.
/// </summary>
public sealed class WorkerHeartbeatService(
    ILogger<WorkerHeartbeatService> logger,
    IServiceScopeFactory scopeFactory,
    MqttConnectionState mqtt,
    GatewaySignInState gatewaySignIn,
    PhoneFusionState phoneFusion,
    TimeProvider? clock = null) : PeriodicBackgroundService(logger)
{
    private DateTime UtcNow => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    /// <summary>The file the Worker's and the all-in-one image's HEALTHCHECK read (/tmp in the images).</summary>
    public static readonly string HeartbeatFile = Path.Combine(Path.GetTempPath(), "garagestack-worker.heartbeat");

    internal string FilePath { get; init; } = HeartbeatFile;

    private bool? _wasHealthy;

    // Why the last beat could not reach the database, for the warning that reports the change.
    private Exception? _databaseError;

    protected override string Name => "Worker heartbeat";

    // The API's health check gives the Worker a minute of silence, four beats.
    protected override TimeSpan Interval => TimeSpan.FromSeconds(15);

    protected override Task RunOnceAsync(CancellationToken ct) => BeatAsync(ct);

    internal async Task BeatAsync(CancellationToken ct)
    {
        var mqttConnected = mqtt.IsConnected;
        var databaseReachable = await TellTheApiAsync(mqttConnected, ct);

        var healthy = mqttConnected && databaseReachable;
        if (healthy)
            await File.WriteAllTextAsync(FilePath, UtcNow.ToString("O"), ct);

        // State changes only: a beat every 15 seconds is not news. Not healthy yet at start-up is
        // not news either, since the broker connection is still being made.
        if (_wasHealthy != healthy && (healthy || _wasHealthy == true))
        {
            if (healthy)
                logger.LogInformation("Worker is healthy");
            else
                logger.LogWarning(databaseReachable ? null : _databaseError, "Worker is unhealthy: broker {Mqtt}, database {Database}",
                    mqttConnected ? "connected" : "disconnected", databaseReachable ? "reachable" : "unreachable");
        }
        _wasHealthy = healthy;
    }

    /// <returns>Whether the database answered, which the notification needs anyway.</returns>
    private async Task<bool> TellTheApiAsync(bool mqttConnected, CancellationToken ct)
    {
        _databaseError = null;
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            if (!await db.Database.CanConnectAsync(ct)) return false;

            var heartbeat = new WorkerHeartbeatPayload(mqttConnected, gatewaySignIn.SignedIn, phoneFusion.Paused);
            await db.Database.NotifyAsync(PgChannels.WorkerHeartbeat, heartbeat.ToJson(), ct);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The database going away mid-beat. Logged in full once, with the state change it
            // causes; every beat in between only at Debug.
            _databaseError = ex;
            logger.LogDebug(ex, "Heartbeat could not reach the database");
            return false;
        }
    }
}
