using System.Text;
using GarageStack.Core.Configuration;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using Microsoft.Extensions.Options;
using MQTTnet;

namespace GarageStack.Api.Services;

public class MqttPublisher(IOptions<MqttOptions> options, ILogger<MqttPublisher> logger)
    : IHostedService, IMqttPublisher, IRetainedMqttPublisher
{
    private static readonly TimeSpan OutageReminder = TimeSpan.FromMinutes(5);

    private readonly MqttOptions _options = options.Value;
    // Every health check tries again, so without this a broker that is down fills the log.
    private readonly OutageLog _outage = new(logger, "MQTT publisher connection", OutageReminder);
    private IMqttClient? _client;
    private MqttClientOptions? _clientOptions;
    // A command and a health check can both find the client disconnected at once; MQTTnet throws
    // when a second connect starts while the first is still running.
    private readonly SemaphoreSlim _connectGate = new(1, 1);

    public async Task StartAsync(CancellationToken ct)
    {
        var optionsBuilder = new MqttClientOptionsBuilder()
            .WithTcpServer(_options.Host, _options.Port)
            .WithClientId("garagestack-api")
            .WithCleanSession();

        if (!string.IsNullOrWhiteSpace(_options.Username))
            optionsBuilder.WithCredentials(_options.Username, _options.Password);

        _clientOptions = optionsBuilder.Build();

        var factory = new MqttClientFactory();
        _client = factory.CreateMqttClient();

        // A broker that is not there yet does not hold the API up: commands fail until it is.
        await EnsureConnectedAsync(ct);
    }

    /// <summary>
    /// Connects again when the link dropped, which it otherwise only does when the next command is
    /// sent. The health check calls this too, so a broker that came back is noticed before then.
    /// </summary>
    /// <returns>Whether the publisher is connected.</returns>
    public async Task<bool> EnsureConnectedAsync(CancellationToken ct)
    {
        if (_client is null || _clientOptions is null) return false;
        if (_client.IsConnected) return true;

        await _connectGate.WaitAsync(ct);
        try
        {
            if (_client.IsConnected) return true;
            await _client.ConnectAsync(_clientOptions, ct);
            logger.LogInformation("MQTT publisher connected to {Host}:{Port}", _options.Host, _options.Port);
            _outage.Recovered();
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _outage.Failed(ex);
            return false;
        }
        finally
        {
            _connectGate.Release();
        }
    }

    public Task PublishAsync(string topic, string payload, CancellationToken ct = default) =>
        PublishAsync(topic, payload, retain: false, ct);

    /// <summary>
    /// Publishes a message the broker keeps for whoever subscribes later, such as Home Assistant's
    /// discovery configs. An empty payload removes the retained message.
    /// </summary>
    public Task PublishRetainedAsync(string topic, string payload, CancellationToken ct = default) =>
        PublishAsync(topic, payload, retain: true, ct);

    private async Task PublishAsync(string topic, string payload, bool retain, CancellationToken ct)
    {
        if (_client is null || !await EnsureConnectedAsync(ct))
            throw new InvalidOperationException("MQTT broker not reachable");

        var message = new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithPayload(Encoding.UTF8.GetBytes(payload))
            .WithQualityOfServiceLevel(MQTTnet.Protocol.MqttQualityOfServiceLevel.AtLeastOnce)
            .WithRetainFlag(retain)
            .Build();

        await _client.PublishAsync(message, ct);

        // Topics carry the MG account email and VIN - redacted before logging at Information
        // level, which persists to 30-day rotating files. The full topic (useful for
        // troubleshooting) is still available at Debug level when DEBUG_LOGS is enabled.
        logger.LogInformation("Published MQTT topic={Topic} payloadBytes={PayloadBytes}",
            LogRedaction.MqttTopic(topic), Encoding.UTF8.GetByteCount(payload));
        logger.LogDebug("Published MQTT full topic={Topic}", topic.ReplaceLineEndings(" "));
    }

    public async Task StopAsync(CancellationToken ct)
    {
        if (_client?.IsConnected == true)
            await _client.DisconnectAsync(cancellationToken: ct);
    }
}
