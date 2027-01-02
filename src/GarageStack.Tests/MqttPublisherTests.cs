using System.Net;
using System.Net.Sockets;
using System.Text;
using GarageStack.Api.Services;
using GarageStack.Core.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GarageStack.Tests;

public class MqttPublisherTests
{
    private readonly RecordingLogger<MqttPublisher> _logger = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private MqttPublisher Publisher(int port) =>
        new(Options.Create(new MqttOptions { Host = "127.0.0.1", Port = port }), _logger);

    /// <summary>As much of a broker as one publisher needs: it accepts the sign-in and confirms each message.</summary>
    private sealed class Broker : IAsyncDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _serving;

        public List<(string Topic, string Payload, bool Retain)> Received { get; } = [];

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public Broker(int port = 0)
        {
            _listener = new TcpListener(IPAddress.Loopback, port);
            _listener.Start();
            _serving = ServeAsync();
        }

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            await _serving;
            _listener.Stop();
            _stop.Dispose();
        }

        private async Task ServeAsync()
        {
            try
            {
                while (true)
                {
                    using var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                    await TalkAsync(client.GetStream());
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException)
            {
                // Closed by the test, or by the publisher going away.
            }
        }

        private async Task TalkAsync(NetworkStream stream)
        {
            var version5 = false;
            while (await ReadByteAsync(stream) is { } header)
            {
                var length = 0;
                for (var shift = 0; await ReadByteAsync(stream) is { } part; shift += 7)
                {
                    length |= (part & 0x7F) << shift;
                    if ((part & 0x80) == 0) break;
                }
                var body = new byte[length];
                await stream.ReadExactlyAsync(body, _stop.Token);

                switch (header >> 4)
                {
                    case 1: // CONNECT: the protocol name "MQTT", then its version
                        version5 = body[6] == 5;
                        await stream.WriteAsync(version5 ? new byte[] { 0x20, 3, 0, 0, 0 } : new byte[] { 0x20, 2, 0, 0 }, _stop.Token);
                        break;
                    case 3: // PUBLISH at QoS 1: topic, packet id, (version 5: no properties), payload
                        var topicLength = body[0] << 8 | body[1];
                        var afterId = 2 + topicLength + 2;
                        Received.Add((
                            Encoding.UTF8.GetString(body, 2, topicLength),
                            Encoding.UTF8.GetString(body.AsSpan(version5 ? afterId + 1 : afterId)),
                            (header & 1) == 1));
                        await stream.WriteAsync(new byte[] { 0x40, 2, body[afterId - 2], body[afterId - 1] }, _stop.Token);
                        break;
                }
            }
        }

        private async Task<byte?> ReadByteAsync(NetworkStream stream)
        {
            var one = new byte[1];
            return await stream.ReadAsync(one, _stop.Token) == 0 ? null : one[0];
        }
    }

    // A port nothing listens on.
    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    [Fact]
    public async Task ACommand_ReachesTheBroker_AndOnlyARetainedMessageIsKept()
    {
        await using var broker = new Broker();
        var publisher = Publisher(broker.Port);
        await publisher.StartAsync(Ct);

        await publisher.PublishAsync("saic/user@example.com/vehicles/FAKEVN00000000001/doors/locked/set", "True", Ct);
        await publisher.PublishRetainedAsync("homeassistant/sensor/x/config", "{}", Ct);

        Assert.Equal(
            [("saic/user@example.com/vehicles/FAKEVN00000000001/doors/locked/set", "True", false), ("homeassistant/sensor/x/config", "{}", true)],
            broker.Received);
        // The account and the VIN in the topic stay out of the log files.
        Assert.DoesNotContain(_logger.Entries, e => e.Level >= LogLevel.Information
            && (e.Message.Contains("user@example.com") || e.Message.Contains("FAKEVN00000000001")));
        await publisher.StopAsync(Ct);
    }

    // The health check asks every few seconds whether the broker is there.
    [Fact]
    public async Task ABrokerThatIsDown_IsLoggedOnce_AndItsReturnToo()
    {
        var port = FreePort();
        var publisher = Publisher(port);

        await publisher.StartAsync(Ct);
        for (var i = 0; i < 3; i++)
            Assert.False(await publisher.EnsureConnectedAsync(Ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => publisher.PublishAsync("topic", "payload", Ct));

        var failure = Assert.Single(_logger.Entries, e => e.Level >= LogLevel.Information);
        Assert.Equal(LogLevel.Error, failure.Level);

        await using var broker = new Broker(port);
        Assert.True(await publisher.EnsureConnectedAsync(Ct));
        Assert.Contains(_logger.Entries, e => e.Level == LogLevel.Information && e.Message.Contains("recovered"));
        await publisher.StopAsync(Ct);
    }

    [Fact]
    public async Task BeforeItStarts_ItIsNotConnected()
    {
        Assert.False(await Publisher(1).EnsureConnectedAsync(Ct));
    }
}
