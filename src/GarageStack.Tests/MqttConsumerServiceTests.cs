using GarageStack.Core.Configuration;
using GarageStack.Core.Interfaces;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using GarageStack.Worker.Mqtt;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MQTTnet;
using MQTTnet.Diagnostics.PacketInspection;
using MQTTnet.Packets;

namespace GarageStack.Tests;

// Drives the consumer service itself: its reconnect loop, and which handler each message
// reaches. The handlers' own decisions are tested in their own classes (TelemetryHandlerTests,
// VehicleMessageHandlerTests). FakePushSender / FakeServiceScopeFactory live in WorkerTestFakes.cs.

// ---------------------------------------------------------------------------
// FakeMqttClient -- controllable IMqttClient for reconnect-loop tests
// ---------------------------------------------------------------------------

file sealed class FakeMqttClient : IMqttClient
{
    private readonly Queue<Func<CancellationToken, Task>> _connectBehaviors = new();
    private readonly SemaphoreSlim _connectCalled = new(0);
    private Func<MqttApplicationMessageReceivedEventArgs, Task>? _msgHandler;
    private Func<MqttClientDisconnectedEventArgs, Task>? _disconnectedHandler;

    public int ConnectCount { get; private set; }
    public bool IsConnected { get; private set; }
    public MqttClientOptions Options { get; } = new();

    public event Func<MqttApplicationMessageReceivedEventArgs, Task>? ApplicationMessageReceivedAsync
    {
        add => _msgHandler += value;
        remove => _msgHandler -= value;
    }

    public event Func<MqttClientConnectedEventArgs, Task>? ConnectedAsync { add { } remove { } }
    public event Func<MqttClientConnectingEventArgs, Task>? ConnectingAsync { add { } remove { } }

    public event Func<MqttClientDisconnectedEventArgs, Task>? DisconnectedAsync
    {
        add => _disconnectedHandler += value;
        remove => _disconnectedHandler -= value;
    }

    public event Func<InspectMqttPacketEventArgs, Task>? InspectPacketAsync { add { } remove { } }

    // Queue a one-shot behavior for the next ConnectAsync call.
    // If nothing is queued, ConnectAsync returns success immediately.
    public void QueueConnectBehavior(Func<CancellationToken, Task> behavior) =>
        _connectBehaviors.Enqueue(behavior);

    public async Task<MqttClientConnectResult> ConnectAsync(MqttClientOptions options, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ConnectCount++;
        _connectCalled.Release();

        if (_connectBehaviors.TryDequeue(out var behavior))
            await behavior(ct); // may throw to simulate connection error

        IsConnected = true;
        return new MqttClientConnectResult();
    }

    public Task<MqttClientSubscribeResult> SubscribeAsync(MqttClientSubscribeOptions options, CancellationToken ct) =>
        Task.FromResult<MqttClientSubscribeResult>(null!);

    public Task DisconnectAsync(MqttClientDisconnectOptions? options = null, CancellationToken ct = default)
    {
        IsConnected = false;
        return Task.CompletedTask;
    }

    // Call from a test to simulate the broker closing the connection.
    public async Task TriggerDisconnectAsync()
    {
        IsConnected = false;
        if (_disconnectedHandler is not null)
        {
            var args = new MqttClientDisconnectedEventArgs(
                true,
                new MqttClientConnectResult(),
                MqttClientDisconnectReason.NormalDisconnection,
                string.Empty,
                new List<MqttUserProperty>(),
                null!);
            await _disconnectedHandler(args);
        }
    }

    // Waits until ConnectAsync is called one more time (with a generous timeout).
    public Task WaitForConnectAsync(TimeSpan? timeout = null) =>
        _connectCalled.WaitAsync(timeout ?? TimeSpan.FromSeconds(5));

    // Call from a test to simulate an incoming message on the subscribed topics. retain marks it as
    // the broker's replay of a retained message rather than a live publish.
    public Task TriggerMessageAsync(string topic, string payload, bool retain = false)
    {
        if (_msgHandler is null) return Task.CompletedTask;

        var message = new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithPayload(payload)
            .WithRetainFlag(retain)
            .Build();
        var args = new MqttApplicationMessageReceivedEventArgs(
            "test-client", message, new MqttPublishPacket(), (_, _) => Task.CompletedTask);
        return _msgHandler(args);
    }

    public Task PingAsync(CancellationToken ct) => Task.CompletedTask;
    public Task<MqttClientPublishResult> PublishAsync(MqttApplicationMessage msg, CancellationToken ct) =>
        throw new NotImplementedException();
    public Task SendEnhancedAuthenticationExchangeDataAsync(MqttEnhancedAuthenticationExchangeData data, CancellationToken ct) =>
        throw new NotImplementedException();
    public Task<MqttClientUnsubscribeResult> UnsubscribeAsync(MqttClientUnsubscribeOptions options, CancellationToken ct) =>
        throw new NotImplementedException();

    public void Dispose() { }
}

// ---------------------------------------------------------------------------
// Testable subclass -- overrides the two virtual hooks
// ---------------------------------------------------------------------------

file sealed class TestableMqttConsumerService : MqttConsumerService
{
    private readonly FakeMqttClient _client;
    private readonly TimeProvider _clock;

    public TestableMqttConsumerService(
        FakePushSender push, FakeMqttClient client, IServiceScopeFactory? scopes = null, MqttConnectionState? connection = null,
        TimeProvider? clock = null)
        : base(NullLogger<MqttConsumerService>.Instance, Options.Create(new MqttOptions()), scopes ?? new FakeServiceScopeFactory(), push, WorkerLocalizer.Notifications(), new CommandAnswerWaiter(), connection ?? new MqttConnectionState(), new GatewaySignInState())
    {
        _client = client;
        _clock = clock ?? TimeProvider.System;
    }

    protected override IMqttClient CreateMqttClient() => _client;

    // Zero-delay retries so reconnect and outage tests complete without sleeping.
    protected override TimeSpan RetryDelay => TimeSpan.Zero;
    protected override TimeSpan DatabaseRetryDelay => TimeSpan.Zero;
    protected override TimeProvider Clock => _clock;

    // Expose ExecuteAsync publicly so tests can drive it directly.
    public Task RunAsync(CancellationToken ct) => ExecuteAsync(ct);
}

// ---------------------------------------------------------------------------
// Reconnect-loop tests -- simulate broker disconnect/reconnect and error paths
// ---------------------------------------------------------------------------

public class MqttConsumerServiceReconnectTests
{
    [Fact]
    public async Task ExecuteAsync_ConnectException_RetriesAndSucceeds()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var client = new FakeMqttClient();

        // First attempt: fail with a connection error.
        client.QueueConnectBehavior(_ => Task.FromException(new System.Net.Sockets.SocketException()));

        var svc = new TestableMqttConsumerService(new FakePushSender(), client);
        var serviceTask = svc.RunAsync(cts.Token);

        // Wait for the failed first attempt and the successful retry.
        await client.WaitForConnectAsync(); // attempt 1 (exception)
        await client.WaitForConnectAsync(); // attempt 2 (success)

        await cts.CancelAsync();
        try { await serviceTask; } catch (OperationCanceledException) { }

        Assert.True(client.ConnectCount >= 2, $"Expected >= 2 connects, got {client.ConnectCount}");
    }

    [Fact]
    public async Task ExecuteAsync_CancellationWhileConnected_ExitsWithoutHanging()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var client = new FakeMqttClient();
        var svc = new TestableMqttConsumerService(new FakePushSender(), client);

        var serviceTask = svc.RunAsync(cts.Token);

        // Wait until connected, then cancel.
        await client.WaitForConnectAsync();
        await cts.CancelAsync();

        // Service must complete without hanging.
        var completed = await Task.WhenAny(serviceTask, Task.Delay(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.Same(serviceTask, completed);
    }

    [Fact]
    public async Task ExecuteAsync_MultipleDisconnects_ReconnectsEachTime()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var client = new FakeMqttClient();
        var svc = new TestableMqttConsumerService(new FakePushSender(), client);

        var serviceTask = svc.RunAsync(cts.Token);

        for (var i = 0; i < 3; i++)
        {
            await client.WaitForConnectAsync();
            await client.TriggerDisconnectAsync();
        }

        await cts.CancelAsync();
        try { await serviceTask; } catch (OperationCanceledException) { }

        Assert.True(client.ConnectCount >= 3, $"Expected >= 3 connects, got {client.ConnectCount}");
    }
}

// ---------------------------------------------------------------------------
// HA discovery payload parsing -- these all resolve before (or independently of)
// the DI scope, so they're reachable with the null-service FakeServiceScopeFactory.
// The assertion is that malformed/incomplete payloads never crash the message
// pipeline, matching HaDiscoveryHandler's early-return / catch-and-log design.
// ---------------------------------------------------------------------------

public class MqttConsumerServiceHaDiscoveryTests
{
    [Theory]
    [InlineData("""{"device":{"identifiers":["FAKEVN00000000001"]}}""")] // missing hw_version
    [InlineData("""{"device":{"hw_version":"MG_BEV_1.0"}}""")] // missing identifiers
    [InlineData("not json but mentions hw_version and identifiers")] // not valid JSON at all
    [InlineData("""{"foo":{"hw_version":"x","identifiers":["VIN"]}}""")] // missing "device" property
    [InlineData("""{"device":{"identifiers":["VIN"],"other":"hw_version"}}""")] // device has no hw_version property
    [InlineData("""{"device":{"hw_version":"MG_BEV_1.0","identifiers":[]}}""")] // empty identifiers array
    [InlineData("""{"device":{"hw_version":"MG_BEV_1.0","identifiers":[123,456]}}""")] // non-string identifiers
    public async Task HandleHaDiscovery_IncompleteOrMalformedPayload_DoesNotThrow(string payload)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var client = new FakeMqttClient();
        var svc = new TestableMqttConsumerService(new FakePushSender(), client);
        var serviceTask = svc.RunAsync(cts.Token);
        await client.WaitForConnectAsync();

        // Should return quietly (or be caught internally) rather than propagate.
        await client.TriggerMessageAsync("homeassistant/sensor/garagestack/config", payload);

        await cts.CancelAsync();
        try { await serviceTask; } catch (OperationCanceledException) { }
    }

    [Fact]
    public async Task HandleHaDiscovery_ValidPayload_DoesNotThrowEvenWhenScopeResolutionFails()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var client = new FakeMqttClient();
        var svc = new TestableMqttConsumerService(new FakePushSender(), client);
        var serviceTask = svc.RunAsync(cts.Token);
        await client.WaitForConnectAsync();
        const string payload = """{"device":{"hw_version":"MG_BEV_1.0","identifiers":["FAKEVN00000000001"],"model":"MG4"}}""";

        // FakeServiceScopeFactory resolves no real services, so the DB write inside
        // HaDiscoveryHandler will fail - but it's caught and logged, not thrown.
        await client.TriggerMessageAsync("homeassistant/sensor/garagestack/config", payload);

        await cts.CancelAsync();
        try { await serviceTask; } catch (OperationCanceledException) { }
    }

    // Other devices announce themselves under homeassistant/ with hw_version and identifiers too.
    [Theory]
    [InlineData("zigbee2mqtt_0x00158d0001a2b3c4", false)]
    [InlineData("esphome-garage-door", false)]
    [InlineData("FAKEVN00000000001", true)]
    public async Task HandleHaDiscovery_OnlyAVinCreatesAVehicle(string identifier, bool creates)
    {
        var ct = TestContext.Current.CancellationToken;
        var databaseName = Guid.NewGuid().ToString();
        await using var services = new ServiceCollection()
            .AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(databaseName))
            .AddScoped<IVehicleRepository, VehicleRepository>()
            .BuildServiceProvider();
        var handler = new HaDiscoveryHandler(
            NullLogger.Instance, new VehicleResolver(services.GetRequiredService<IServiceScopeFactory>()));
        var payload = $$$"""{"device":{"hw_version":"1.2.3","identifiers":["{{{identifier}}}"],"model":"Door sensor"}}""";

        await handler.TryHandleAsync(new MqttMessage("homeassistant/sensor/device/config", payload, Retain: true), ct);

        await using var scope = services.CreateAsyncScope();
        Assert.Equal(creates ? 1 : 0, await scope.ServiceProvider.GetRequiredService<AppDbContext>().Vehicles.CountAsync(ct));
    }

    // Home Assistant takes a version as a number, one identifier as a bare text, and a payload of
    // nothing to remove a device. None of it is a car, and none of it is worth a line in the log.
    [Theory]
    [InlineData("""{"device":{"hw_version":2,"identifiers":["esphome-garage-door"]}}""")]
    [InlineData("""{"device":{"hw_version":2,"identifiers":["FAKEVN00000000001"]}}""")]
    [InlineData("""{"device":{"hw_version":"2.0","identifiers":"zigbee2mqtt_0x00158d0001a2b3c4"}}""")]
    [InlineData("""{"device":{"hw_version":"2.0","identifiers":{"id":"x"}}}""")]
    [InlineData("""{"device":"hw_version and identifiers"}""")]
    [InlineData("""["hw_version","identifiers"]""")]
    [InlineData("hw_version and identifiers, but not JSON")]
    public async Task HandleHaDiscovery_AnotherDevicesMessage_IsPassedOverQuietly(string payload)
    {
        var logger = new RecordingLogger<HaDiscoveryHandler>();
        var scopes = new FakeServiceScopeFactory();
        var handler = new HaDiscoveryHandler(logger, new VehicleResolver(scopes));

        Assert.True(await handler.TryHandleAsync(
            new MqttMessage("homeassistant/sensor/device/config", payload, Retain: true), TestContext.Current.CancellationToken));

        Assert.DoesNotContain(logger.Entries, e => e.Level > LogLevel.Debug);
        Assert.Equal(0, scopes.CreatedScopes);
    }

    // The gateway announces each of a car's entities with the same device block.
    [Fact]
    public async Task HandleHaDiscovery_RepeatedDeviceBlock_IsStoredOnceUntilItChanges()
    {
        var ct = TestContext.Current.CancellationToken;
        var databaseName = Guid.NewGuid().ToString();
        await using var services = new ServiceCollection()
            .AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(databaseName))
            .AddScoped<IVehicleRepository, VehicleRepository>()
            .BuildServiceProvider();
        var scopes = new CountingScopeFactory(services.GetRequiredService<IServiceScopeFactory>());
        var handler = new HaDiscoveryHandler(NullLogger.Instance, new VehicleResolver(scopes));
        static MqttMessage Announce(string entity, string hwVersion) => new(
            $"homeassistant/sensor/{entity}/config",
            $$$"""{"device":{"hw_version":"{{{hwVersion}}}","identifiers":["FAKEVN00000000001"],"model":"MG4"}}""",
            Retain: true);

        await handler.TryHandleAsync(Announce("soc", "1.0"), ct);
        await handler.TryHandleAsync(Announce("range", "1.0"), ct);
        await handler.TryHandleAsync(Announce("mileage", "1.0"), ct);
        Assert.Equal(1, scopes.Created);

        await handler.TryHandleAsync(Announce("soc", "2.0"), ct);
        Assert.Equal(2, scopes.Created);
        await using var scope = services.CreateAsyncScope();
        var vehicle = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Vehicles.SingleAsync(ct);
        Assert.Contains("\"hw_version\":\"2.0\"", vehicle.ConfigJson);
    }

    private sealed class CountingScopeFactory(IServiceScopeFactory inner) : IServiceScopeFactory
    {
        public int Created { get; private set; }

        public IServiceScope CreateScope()
        {
            Created++;
            return inner.CreateScope();
        }
    }
}

// ---------------------------------------------------------------------------
// Every database step starts by resolving the vehicle in a new scope, so the fake scope
// factory's count tells a message acted on from a skipped one. The fake resolves no services,
// so the step then fails, which the service catches and logs.
// ---------------------------------------------------------------------------

file static class MqttConsumerHarness
{
    public static async Task<int> ScopesCreatedByAsync(string topic, string payload, bool retain)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var client = new FakeMqttClient();
        var scopes = new FakeServiceScopeFactory();
        var svc = new TestableMqttConsumerService(new FakePushSender(), client, scopes);
        var serviceTask = svc.RunAsync(cts.Token);
        await client.WaitForConnectAsync();

        await client.TriggerMessageAsync(topic, payload, retain);
        await svc.WhenIdleAsync(cts.Token);

        await cts.CancelAsync();
        try { await serviceTask; } catch (OperationCanceledException) { }
        return scopes.CreatedScopes;
    }
}

// PostgreSQL restarting (an update of its container) must not cost the readings of that stretch.
public class MqttConsumerServiceDatabaseOutageTests
{
    private const string RangeTopic = "saic/user@example.com/vehicles/FAKEVN00000000001/drivetrain/range";

    [Fact]
    public async Task DatabaseDown_ReadingIsStoredOnceItIsBack_AtTheTimeItArrived()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(10));
        await using var services = TelemetryHandlerTests.CreateMqttServices();
        var arrived = new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.Zero);
        var clock = new FixedTimeProvider(arrived);
        // Three refused tries, each a minute on: the reading is stored three minutes late.
        var scopes = new DatabaseDownScopeFactory(
            services.GetRequiredService<IServiceScopeFactory>(), failures: 3, onRefused: () => clock.Advance(TimeSpan.FromMinutes(1)));
        var client = new FakeMqttClient();
        var svc = new TestableMqttConsumerService(new FakePushSender(), client, scopes, clock: clock);
        var serviceTask = svc.RunAsync(cts.Token);
        await client.WaitForConnectAsync();

        await client.TriggerMessageAsync(RangeTopic, "41.5");
        await svc.WhenIdleAsync(cts.Token);
        await cts.CancelAsync();
        try { await serviceTask; } catch (OperationCanceledException) { }

        Assert.Equal(3, scopes.Refused);
        await using var scope = services.CreateAsyncScope();
        var row = await scope.ServiceProvider.GetRequiredService<AppDbContext>().TelemetrySnapshots.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(arrived.UtcDateTime, row.RecordedAt);
        Assert.Equal(41.5, row.ElectricRangeKm);
    }

    // EF logs each failed save as an error of its own, so a long outage is tried less often.
    [Theory]
    [InlineData(1, 3)]
    [InlineData(2, 6)]
    [InlineData(4, 24)]
    [InlineData(5, 30)]
    [InlineData(50, 30)]
    public void DatabaseBackoff_GrowsToHalfAMinute(int attempt, int seconds)
    {
        var svc = new MqttConsumerService(
            NullLogger<MqttConsumerService>.Instance, Options.Create(new MqttOptions()), new FakeServiceScopeFactory(),
            new FakePushSender(), WorkerLocalizer.Notifications(), new CommandAnswerWaiter(), new MqttConnectionState(), new GatewaySignInState());

        Assert.Equal(TimeSpan.FromSeconds(seconds), svc.DatabaseBackoff(attempt));
    }
}

public class MqttConsumerServiceCommandResultTests
{
    private const string LockResultTopic = "saic/user/vehicles/FAKEVN00000000001/doors/locked/result";

    private static Task<int> ScopesCreatedByAsync(string topic, string payload, bool retain) =>
        MqttConsumerHarness.ScopesCreatedByAsync(topic, payload, retain);

    [Theory]
    [InlineData("Success")]
    [InlineData("Failed: vehicle is not online")]
    public async Task LiveResult_IsForwarded(string payload)
    {
        Assert.Equal(1, await ScopesCreatedByAsync(LockResultTopic, payload, retain: false));
    }

    // The broker replays the last retained result per command on every subscribe: forwarding it
    // would show a browser an old failure as if it had just happened.
    [Fact]
    public async Task RetainedResult_IsNotForwarded()
    {
        Assert.Equal(0, await ScopesCreatedByAsync(LockResultTopic, "Failed: vehicle is not online", retain: true));
    }

    // The gateway repeats every failure as a command/error event; the /result topic already carried it.
    [Fact]
    public async Task CommandErrorEvent_IsNotForwarded()
    {
        const string payload = """{"event_type":"command_error","command":"doors/locked/set","detail":"vehicle is not online"}""";

        Assert.Equal(0, await ScopesCreatedByAsync(
            "saic/user/vehicles/FAKEVN00000000001/command/error", payload, retain: false));
    }
}

// MG app messages reach VehicleMessageHandler; its own decisions are in VehicleMessageHandlerTests.
public class MqttConsumerServiceVehicleMessageTests
{
    private const string VehiclePrefix = "saic/user/vehicles/FAKEVN00000000001/";
    private const string EventPayload = """{"event_type":"vehicle_message","title":"Vehicle alarm","content":"x","message_type":"301"}""";

    [Fact]
    public async Task LiveEvent_IsHandled()
    {
        Assert.Equal(1, await MqttConsumerHarness.ScopesCreatedByAsync(
            VehiclePrefix + GatewayVehicleMessage.EventSubtopic, EventPayload, retain: false));
    }

    [Fact]
    public async Task RetainedEvent_IsNotHandled()
    {
        Assert.Equal(0, await MqttConsumerHarness.ScopesCreatedByAsync(
            VehiclePrefix + GatewayVehicleMessage.EventSubtopic, EventPayload, retain: true));
    }

    // Only a retained id is recorded; a live one waits for its event.
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task MessageId_IsRecordedOnlyWhenRetained(bool retain, int expectedScopes)
    {
        Assert.Equal(expectedScopes, await MqttConsumerHarness.ScopesCreatedByAsync(
            VehiclePrefix + GatewayVehicleMessage.IdSubtopic, "1234567890123456789", retain));
    }

    [Fact]
    public async Task MessageTime_IsOnlyTracked()
    {
        Assert.Equal(0, await MqttConsumerHarness.ScopesCreatedByAsync(
            VehiclePrefix + GatewayVehicleMessage.SentAtSubtopic, "2026-09-25T10:00:00+00:00", retain: false));
    }
}

// The heartbeat reads this state; it has to follow the broker link both ways.
public class MqttConsumerServiceConnectionStateTests
{
    [Fact]
    public async Task ConnectionState_FollowsTheBrokerLink()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var client = new FakeMqttClient();
        var state = new MqttConnectionState();
        var svc = new TestableMqttConsumerService(new FakePushSender(), client, connection: state);

        var serviceTask = svc.RunAsync(cts.Token);
        await client.WaitForConnectAsync();
        Assert.True(SpinWait.SpinUntil(() => state.IsConnected, TimeSpan.FromSeconds(5)), "connected after subscribing");

        // The test service retries without a delay, so the reconnect would otherwise race the check
        // below and could already be back online. Holding the next connect open until shutdown
        // checks the state while the broker is gone, as it would be during a real outage.
        client.QueueConnectBehavior(ct => Task.Delay(Timeout.Infinite, ct));
        await client.TriggerDisconnectAsync();
        await client.WaitForConnectAsync();
        Assert.Equal(2, client.ConnectCount);
        Assert.False(state.IsConnected);

        await cts.CancelAsync();
        try { await serviceTask; } catch (OperationCanceledException) { }
        Assert.False(state.IsConnected);
    }
}
