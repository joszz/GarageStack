using GarageStack.Api;
using GarageStack.Api.Health;
using GarageStack.Api.Hubs;
using GarageStack.Api.Services;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Extensions;
using GarageStack.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace GarageStack.Tests;

/// <summary>What the API makes of each message from the Worker, and how it listens for them.</summary>
public sealed class TelemetryNotificationServiceTests : IAsyncDisposable
{
    private const string Vin = "FAKEVN00000000001";

    private readonly RecordingHub _hub = new();
    private readonly VehicleFollowers _followers = new();
    private readonly VehicleCommandGate _gate = new(TimeSpan.FromSeconds(30));
    private readonly WorkerHeartbeatMonitor _heartbeats = new(TimeProvider.System);
    private readonly PhoneFusionMonitor _phoneFusion = new();
    private readonly ManualClock _clock = new();
    private readonly RecordingLogger<TelemetryNotificationService> _logger = new();
    private readonly Publisher _publisher = new();
    private readonly ServiceProvider _services;
    private readonly CountingScopes _scopes;

    public TelemetryNotificationServiceTests()
    {
        var name = Guid.NewGuid().ToString();
        _services = new ServiceCollection()
            .AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(name))
            .AddScoped<IVehicleRepository, VehicleRepository>()
            .AddScoped<ITelemetryRepository>(sp => new TelemetryRepository(sp.GetRequiredService<AppDbContext>()))
            .BuildServiceProvider();
        _scopes = new CountingScopes(_services.GetRequiredService<IServiceScopeFactory>());

        using var scope = _services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Vehicles.Add(new Vehicle { Id = 1, Vin = Vin, SaicUser = "user" });
        db.TelemetrySnapshots.Add(new TelemetrySnapshot { VehicleId = 1, RecordedAt = DateTime.UtcNow, EvSocPercent = 64 });
        db.SaveChanges();
    }

    public async ValueTask DisposeAsync() => await _services.DisposeAsync();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TelemetryNotificationService Service(string? connectionString = null) => new(
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:DefaultConnection"] = connectionString })
            .Build(),
        _hub, _followers, _scopes, _gate,
        new VehicleCommandRequestHandler(_scopes, new VehicleCommandSender(_publisher, _gate), NullLogger<VehicleCommandRequestHandler>.Instance),
        _heartbeats, new GatewaySignInMonitor(_hub, NullLogger<GatewaySignInMonitor>.Instance), _phoneFusion,
        new ClimateRunBroadcaster(_hub, NullLogger<ClimateRunBroadcaster>.Instance),
        _clock, _logger);

    private sealed class Publisher : IMqttPublisher
    {
        private readonly TaskCompletionSource<string> _published = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<string> Published => _published.Task.WaitAsync(TimeSpan.FromSeconds(5), Ct);

        public Task PublishAsync(string topic, string payload, CancellationToken ct = default)
        {
            _published.TrySetResult($"{topic}={payload}");
            return Task.CompletedTask;
        }
    }

    private sealed class CountingScopes(IServiceScopeFactory inner) : IServiceScopeFactory
    {
        private int _created;
        public int Created => Volatile.Read(ref _created);

        public IServiceScope CreateScope()
        {
            Interlocked.Increment(ref _created);
            return inner.CreateScope();
        }
    }

    /// <summary>A wait lasts until the test ends it.</summary>
    private sealed class ManualClock : TimeProvider
    {
        private readonly List<Wait> _waits = [];

        public int Waiting
        {
            get { lock (_waits) return _waits.Count; }
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Assert.Equal(TelemetryNotificationService.QuietPeriod, dueTime);
            var wait = new Wait(this, () => callback(state));
            lock (_waits) _waits.Add(wait);
            return wait;
        }

        public void EndWaits()
        {
            List<Wait> due;
            lock (_waits) due = [.. _waits];
            due.ForEach(w => w.Elapse());
        }

        private sealed class Wait(ManualClock clock, Action elapse) : ITimer
        {
            public void Elapse() => elapse();
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose()
            {
                lock (clock._waits) clock._waits.Remove(this);
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }

    private static async Task UntilAsync(Func<bool> reached)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        while (!reached()) await Task.Delay(5, deadline.Token);
    }

    private List<(string Group, string Method, object? Arg)> Sent
    {
        get { lock (_hub.Sent) return [.. _hub.Sent]; }
    }

    [Fact]
    public async Task ABurstOfReadings_IsOneUpdate_ToTheBrowsersFollowingThatCar()
    {
        _followers.Add(1, "phone");
        var service = Service();

        service.Handle(PgChannels.TelemetryUpdated, "1", Ct);
        await UntilAsync(() => _clock.Waiting == 1);
        service.Handle(PgChannels.TelemetryUpdated, "1", Ct);
        service.Handle(PgChannels.TelemetryUpdated, "1", Ct);
        // The waits that were cut short are gone before the last one ends.
        await UntilAsync(() => _clock.Waiting == 1);
        Assert.Empty(Sent);
        _clock.EndWaits();
        await UntilAsync(() => Sent.Count > 0);

        var (group, method, arg) = Assert.Single(Sent);
        Assert.Equal((TelemetryHub.GroupFor(1), "telemetryUpdated"), (group, method));
        Assert.Equal(64, Assert.IsType<TelemetrySnapshot>(arg).EvSocPercent);
    }

    // The car reports all day; with no page open nothing is read or worked out for it.
    [Fact]
    public async Task WithNobodyFollowingTheCar_NothingIsRead()
    {
        _followers.Add(2, "phone");
        var service = Service();

        service.Handle(PgChannels.TelemetryUpdated, "1", Ct);
        await UntilAsync(() => _clock.Waiting == 1);
        _clock.EndWaits();
        await UntilAsync(() => _clock.Waiting == 0);

        Assert.Equal(0, _scopes.Created);
        Assert.Empty(Sent);
    }

    [Fact]
    public async Task ACommandResult_FreesTheCarForTheNextCommand_AndReachesItsBrowsers()
    {
        await _gate.RunAsync(Vin, "doors/locked", () => Task.CompletedTask, Ct);

        Service().Handle(
            PgChannels.CommandResult, new CommandResultPayload(1, Vin, "doors/locked", false, "vehicle offline").ToJson(), Ct);

        Assert.Equal(new CommandResultMessage("lock", false, "vehicle offline"), await _hub.WaitForAsync("commandResult"));
        Assert.Equal(TelemetryHub.GroupFor(1), Assert.Single(Sent).Group);
        // Would wait half a minute for the gate if the answer had not freed it.
        await _gate.RunAsync(Vin, "doors/locked", () => Task.CompletedTask, Ct).WaitAsync(TimeSpan.FromSeconds(5), Ct);
    }

    [Fact]
    public async Task ACommandResultForNoCommandOfTheApi_IsNotPassedOn()
    {
        Service().Handle(PgChannels.CommandResult, new CommandResultPayload(1, Vin, "refresh/period/active", true, null).ToJson(), Ct);

        await UntilAsync(() => _logger.Entries.Count > 0);
        Assert.Empty(Sent);
    }

    [Fact]
    public async Task ACommandTheWorkerAsksFor_IsSentToTheCar()
    {
        Service().Handle(
            PgChannels.VehicleCommandRequested, new VehicleCommandRequestPayload("req1", Vin, "climate", "on").ToJson(), Ct);

        Assert.Equal($"saic/user/vehicles/{Vin}/climate/remoteClimateState/set=on", await _publisher.Published);
    }

    [Fact]
    public async Task ANotification_ReachesEveryBrowser_AndATripAndAClimateRunThoseOfTheCar()
    {
        var service = Service();

        service.Handle(
            PgChannels.NotificationCreated,
            new NotificationCreatedPayload(7, "Title", "Body", DateTime.UtcNow, null, null, 3, false).ToJson(), Ct);
        service.Handle(PgChannels.TripCompleted, "1", Ct);
        service.Handle(PgChannels.ClimateRunChanged, "1", Ct);
        await UntilAsync(() => Sent.Count == 3);

        Assert.Equal(7, Assert.IsType<NotificationCreatedPayload>(Sent.Single(s => s.Group == RecordingHub.AllGroup).Arg).Id);
        Assert.Equal(
            ["tripCompleted", ClimateRunBroadcaster.EventName],
            Sent.Where(s => s.Group == TelemetryHub.GroupFor(1)).Select(s => s.Method).OrderDescending());
    }

    [Fact]
    public async Task AHeartbeat_TellsTheWorkerIsThere_AndThatPhoneGpsStandsStill()
    {
        var pause = new PhoneFusionPause("unreachable", DateTime.UtcNow);

        Service().Handle(PgChannels.WorkerHeartbeat, new WorkerHeartbeatPayload(true, false, pause).ToJson(), Ct);

        Assert.Equal(HealthStatus.Healthy, _heartbeats.Evaluate(TimeSpan.FromMinutes(1)).Status);
        Assert.Equal(pause.Reason, _phoneFusion.Paused?.Reason);
        await UntilAsync(() => Sent.Count > 0);
        Assert.Equal(GatewaySignInMonitor.ChangedEvent, Assert.Single(Sent).Method);
    }

    [Fact]
    public void WhatCannotBeRead_IsPassedOver_AndAForeignHeartbeatSaidOnce()
    {
        var service = Service();

        service.Handle(PgChannels.WorkerHeartbeat, "not json", Ct);
        service.Handle(PgChannels.WorkerHeartbeat, "not json", Ct);
        service.Handle(PgChannels.TelemetryUpdated, "not a number", Ct);
        service.Handle("another_channel", "1", Ct);

        Assert.Single(_logger.Entries, e => e.Level == LogLevel.Warning);
        Assert.Equal(0, _clock.Waiting);
        Assert.Empty(Sent);
    }

    [Fact]
    public void TheListeningConnection_IsKeptAlive_UnlessTheDeploymentSaysHow()
    {
        static int KeepAlive(string text) =>
            new NpgsqlConnectionStringBuilder(TelemetryNotificationService.ListenConnectionString(text)).KeepAlive;

        Assert.Equal(30, KeepAlive("Host=db;Database=garagestack"));
        Assert.Equal(5, KeepAlive("Host=db;Database=garagestack;Keepalive=5"));
    }

    [Fact]
    public async Task WithoutADatabase_ItSaysSoAndStops()
    {
        using var service = Service();

        await service.StartAsync(Ct);
        await service.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5), Ct);

        Assert.Contains(_logger.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("DefaultConnection"));
    }

    [Fact]
    public async Task AMessageSentInPostgres_ComesThrough()
    {
        await using var database = await PostgresDatabase.CreateAsync(Ct);
        using var service = Service(database.ConnectionString);
        await service.StartAsync(Ct);
        try
        {
            await UntilAsync(() => _logger.Entries.ToList().Any(e => e.Message.StartsWith("Listening", StringComparison.Ordinal)));
            await using var db = database.CreateContext();

            await db.Database.NotifyAsync(
                PgChannels.CommandResult, new CommandResultPayload(1, Vin, "doors/locked", true, null).ToJson(), Ct);

            Assert.Equal(new CommandResultMessage("lock", true, null), await _hub.WaitForAsync("commandResult"));
        }
        finally
        {
            await service.StopAsync(Ct);
        }
    }
}
