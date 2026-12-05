using System.Threading.Channels;
using GarageStack.Core.Configuration;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using MQTTnet;
using MQTTnet.Protocol;

namespace GarageStack.Worker.Mqtt;

/// <summary>
/// Holds the Worker's MQTT connection and hands every message to the first handler that claims
/// it: the gateway's sign-in state, Home Assistant discovery, capability config, MG app messages,
/// command results, and last
/// the telemetry itself. Reconnects for as long as the Worker runs.
///
/// Messages go through a queue, stamped with the time they arrived, and are handled one at a
/// time in that order. While PostgreSQL is not taking connections (a restart, an update of its
/// container) the message at the front is tried again until it is, and the rest wait behind it,
/// so the readings of that stretch are stored late but at their own times instead of lost.
/// </summary>
public class MqttConsumerService : BackgroundService
{
    // About an hour of driving with every topic the gateway publishes; a longer outage drops the
    // oldest readings first, so memory stays bounded.
    internal const int QueueCapacity = 50_000;

    private readonly ILogger<MqttConsumerService> _logger;
    private readonly MqttOptions _options;
    private readonly IReadOnlyList<IMqttMessageHandler> _handlers;
    private readonly MqttConnectionState _connection;
    private readonly Channel<MqttMessage> _queue;
    private int _pending;
    private int _dropped;

    public MqttConsumerService(
        ILogger<MqttConsumerService> logger,
        IOptions<MqttOptions> options,
        IServiceScopeFactory scopeFactory,
        IPushSender pushSender,
        IStringLocalizer<NotificationStrings> strings,
        CommandAnswerWaiter answers,
        MqttConnectionState connection,
        GatewaySignInState signIn)
    {
        _logger = logger;
        _options = options.Value;
        _connection = connection;

        var vehicles = new VehicleResolver(scopeFactory);
        _handlers =
        [
            new AccountStatusHandler(logger, scopeFactory, pushSender, strings, TimeProvider.System, signIn),
            new HaDiscoveryHandler(logger, vehicles),
            new VehicleConfigHandler(logger, vehicles),
            new VehicleMessageHandler(logger, scopeFactory, pushSender, strings, TimeProvider.System),
            new CommandResultHandler(logger, vehicles, answers),
            new TelemetryHandler(logger, vehicles, pushSender, strings),
        ];

        _queue = Channel.CreateBounded<MqttMessage>(
            new BoundedChannelOptions(QueueCapacity) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true },
            _ => OnDropped());
    }

    protected virtual IMqttClient CreateMqttClient() => new MqttClientFactory().CreateMqttClient();
    protected virtual TimeSpan RetryDelay => TimeSpan.FromSeconds(5);

    /// <summary>How long a message waits before it is tried again while the database is down.</summary>
    protected virtual TimeSpan DatabaseRetryDelay => DatabaseStartup.RetryEvery;

    protected virtual TimeProvider Clock => TimeProvider.System;

    // While the broker stays down, how often the log hears about it again (it retries every 5 s).
    private static readonly TimeSpan OutageReminder = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var processing = ProcessQueueAsync(stoppingToken);
        try
        {
            await RunConnectionAsync(stoppingToken);
        }
        finally
        {
            try { await processing; }
            catch (OperationCanceledException) { }

            if (Volatile.Read(ref _pending) is > 0 and var left)
                _logger.LogWarning("Stopping with {Count} MQTT messages not yet stored", left);
        }
    }

    private async Task RunConnectionAsync(CancellationToken stoppingToken)
    {
        using var client = CreateMqttClient();

        client.ApplicationMessageReceivedAsync += Enqueue;

        // CleanSession(false) + a stable ClientId let the broker retain a persistent
        // session across reconnects, so it queues messages for us while we're offline.
        // Actual redelivery still depends on the effective QoS being >=1, i.e. it also
        // requires the saic-mqtt-gateway publisher to publish at QoS >=1 - the broker
        // downgrades delivery to the lower of publish/subscribe QoS.
        var mqttOptionsBuilder = new MqttClientOptionsBuilder()
            .WithTcpServer(_options.Host, _options.Port)
            .WithClientId(_options.ClientId)
            .WithCleanSession(false);

        if (!string.IsNullOrWhiteSpace(_options.Username))
            mqttOptionsBuilder.WithCredentials(_options.Username, _options.Password);

        var mqttOptions = mqttOptionsBuilder.Build();
        var outage = new OutageLog(_logger, "MQTT broker connection", OutageReminder);

        while (!stoppingToken.IsCancellationRequested)
        {
            // Completed when the broker drops the connection so the loop can re-enter connect logic.
            var disconnectedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Func<MqttClientDisconnectedEventArgs, Task> onDisconnected = _ =>
            {
                _connection.Set(false);
                disconnectedTcs.TrySetResult();
                return Task.CompletedTask;
            };

            client.DisconnectedAsync += onDisconnected;
            try
            {
                await client.ConnectAsync(mqttOptions, stoppingToken);
                _logger.LogInformation("Connected to MQTT broker at {Host}:{Port}", _options.Host, _options.Port);

                await client.SubscribeAsync(new MqttClientSubscribeOptionsBuilder()
                    .WithTopicFilter("saic/#", MqttQualityOfServiceLevel.AtLeastOnce)
                    .WithTopicFilter("homeassistant/#", MqttQualityOfServiceLevel.AtLeastOnce)
                    .Build(), stoppingToken);
                _logger.LogInformation("Subscribed to saic/# and homeassistant/#");
                _connection.Set(true);
                outage.Recovered();

                // Waits until the broker disconnects or the host is shutting down.
                await disconnectedTcs.Task.WaitAsync(stoppingToken);
                _logger.LogWarning("MQTT broker disconnected, will reconnect...");
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                outage.Failed(ex);
            }
            finally
            {
                _connection.Set(false);
                client.DisconnectedAsync -= onDisconnected;
                if (client.IsConnected)
                    await client.DisconnectAsync(cancellationToken: CancellationToken.None);
            }

            // Reconnect delay is outside the catch block so OperationCanceledException
            // on shutdown is handled cleanly without nesting exceptions.
            try
            {
                await Task.Delay(RetryDelay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private Task Enqueue(MqttApplicationMessageReceivedEventArgs e)
    {
        var message = new MqttMessage(
            e.ApplicationMessage.Topic,
            e.ApplicationMessage.ConvertPayloadToString() ?? string.Empty,
            e.ApplicationMessage.Retain)
        {
            ReceivedAt = Clock.GetUtcNow().UtcDateTime,
        };

        Interlocked.Increment(ref _pending);
        // A bounded queue that drops its oldest never refuses a write.
        _queue.Writer.TryWrite(message);
        return Task.CompletedTask;
    }

    private void OnDropped()
    {
        Interlocked.Decrement(ref _pending);
        if (Interlocked.Increment(ref _dropped) == 1)
            _logger.LogWarning("The MQTT queue is full ({Capacity} messages) while the database is down; the oldest readings are being dropped", QueueCapacity);
    }

    /// <summary>
    /// Handles the queue in order. A message the database could not take yet stays at the front
    /// and is tried again after <see cref="DatabaseBackoff"/>; any other failure is logged and
    /// the message skipped, so one bad message cannot hold up the rest.
    /// </summary>
    private async Task ProcessQueueAsync(CancellationToken ct)
    {
        var outage = new OutageLog(_logger, "Storing MQTT messages in the database", OutageReminder, Clock);

        await foreach (var message in _queue.Reader.ReadAllAsync(ct))
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await DispatchAsync(message, ct);
                    outage.Recovered();
                    ReportDropped();
                    break;
                }
                catch (Exception ex) when (PostgresErrors.IsNotReadyYet(ex) && !ct.IsCancellationRequested)
                {
                    outage.Failed(ex);
                    await Task.Delay(DatabaseBackoff(attempt), Clock, ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    _logger.LogError(ex, "Failed to handle the MQTT message on {Topic}", LogRedaction.MqttTopic(message.Topic));
                    break;
                }
            }

            Interlocked.Decrement(ref _pending);
        }
    }

    // EF logs every failed save as an error of its own, past OutageLog, so a long outage is tried
    // less often: 3, 6, 12 and 24 seconds apart, then every 30.
    private static readonly TimeSpan MaxDatabaseBackoff = TimeSpan.FromSeconds(30);

    internal TimeSpan DatabaseBackoff(int attempt)
    {
        var delay = DatabaseRetryDelay * Math.Pow(2, Math.Min(attempt - 1, 4));
        return delay < MaxDatabaseBackoff ? delay : MaxDatabaseBackoff;
    }

    private void ReportDropped()
    {
        if (Interlocked.Exchange(ref _dropped, 0) is > 0 and var dropped)
            _logger.LogWarning("{Count} MQTT messages were dropped while the database was down", dropped);
    }

    /// <summary>Completes once every message received so far has been handled. For tests.</summary>
    internal async Task WhenIdleAsync(CancellationToken ct)
    {
        while (Volatile.Read(ref _pending) > 0)
            await Task.Delay(TimeSpan.FromMilliseconds(5), ct);
    }

    private async Task DispatchAsync(MqttMessage message, CancellationToken ct)
    {
        foreach (var handler in _handlers)
        {
            if (await handler.TryHandleAsync(message, ct))
                return;
        }

        _logger.LogDebug("Skipping non-vehicle topic: {Topic}", message.Topic);
    }
}
