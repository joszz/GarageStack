using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GarageStack.Api.Endpoints;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Extensions;
using GarageStack.Data.Repositories;
using GarageStack.Data.Services;
using GarageStack.Worker.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

public class WebhookTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 20, 0, 0, TimeSpan.Zero);

    private static Webhook Hook(int id = 1, params string[] categories) => new()
    {
        Id = id,
        Name = $"Hook {id}",
        Url = $"http://receiver-{id}.example/api/webhook/secret-key",
        Secret = "whsec_test",
        Categories = [.. categories],
    };

    private static WebhookPayload Payload(Vehicle? car = null) =>
        WebhookPayload.For(Guid.NewGuid(), "Low tyre", "Front left: 1.8 bar", NotificationCategories.LowTyre, car, Now);

    [Fact]
    public void Wants_NoChoice_IsEveryType_AndAChoiceIsThoseOnly()
    {
        Assert.True(Hook().Wants(NotificationCategories.WeeklySummary));
        Assert.True(Hook().Wants("something-new"));

        var chosen = Hook(1, NotificationCategories.Maintenance);
        Assert.True(chosen.Wants(NotificationCategories.MaintenanceOverdue(3)));
        Assert.False(chosen.Wants(NotificationCategories.LowTyre));
        Assert.False(chosen.Wants(null));
    }

    [Fact]
    public void Payload_NamesTheCarAndTheGroup()
    {
        var car = new Vehicle { Vin = "FAKEVN00000000001", Model = "MG4", Settings = new VehicleSettings { Name = "Urban" } };
        var json = JsonDocument.Parse(WebhookPayload
            .For(Guid.Empty, "Service", "Brakes", NotificationCategories.MaintenanceOverdue(3), car, Now).ToJson()).RootElement;

        Assert.Equal("maintenance-overdue-3", json.GetProperty("category").GetString());
        Assert.Equal("maintenance", json.GetProperty("group").GetString());
        Assert.Equal("FAKEVN00000000001", json.GetProperty("vin").GetString());
        Assert.Equal("Urban", json.GetProperty("car").GetString());
        Assert.Equal(Now, json.GetProperty("time").GetDateTimeOffset());
    }

    // Worked out by hand here, as a receiver in another language would.
    [Fact]
    public async Task Send_SignsTheBodyWithTheMomentItWasSent()
    {
        var handler = new FakeHttpHandler("{}");
        var payload = Payload();

        var result = await Sender(handler).SendAsync(Hook(), payload, TestContext.Current.CancellationToken);

        Assert.Equal(new WebhookResult(true, 200), result);
        var headers = Assert.Single(handler.RequestHeaders);
        var timestamp = Assert.Single(headers.GetValues("X-GarageStack-Timestamp"));
        Assert.Equal(Now.ToUnixTimeSeconds().ToString(), timestamp);
        Assert.Equal(payload.Id.ToString(), Assert.Single(headers.GetValues("X-GarageStack-Event")));
        var expected = Convert.ToHexString(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes("whsec_test"), Encoding.UTF8.GetBytes($"{timestamp}.{handler.LastRequestBody}")));
        Assert.Equal($"sha256={expected.ToLowerInvariant()}", Assert.Single(headers.GetValues("X-GarageStack-Signature")));
    }

    [Theory]
    [InlineData(HttpStatusCode.Found, false)]
    [InlineData(HttpStatusCode.NotFound, false)]
    [InlineData(HttpStatusCode.TooManyRequests, true)]
    [InlineData(HttpStatusCode.BadGateway, true)]
    public async Task Send_AnyOtherAnswer_IsNotDelivered(HttpStatusCode status, bool worthRetrying)
    {
        var result = await Sender(new FakeHttpHandler("", status)).SendAsync(Hook(), Payload(), TestContext.Current.CancellationToken);

        Assert.Equal((false, (int?)status, worthRetrying), (result.Delivered, result.StatusCode, result.WorthRetrying));
    }

    // With the client the app itself uses, against a real listener: a redirect would hand the
    // notification to an address nobody entered.
    [Fact]
    public async Task Send_ARedirect_IsNotFollowed()
    {
        var ct = TestContext.Current.CancellationToken;
        using var target = new TcpListener(IPAddress.Loopback, 0);
        using var receiver = new TcpListener(IPAddress.Loopback, 0);
        target.Start();
        receiver.Start();
        var answering = AnswerOnceAsync(receiver,
            $"HTTP/1.1 307 Temporary Redirect\r\nLocation: http://{target.LocalEndpoint}/\r\nContent-Length: 0\r\nConnection: close\r\n\r\n", ct);
        await using var services = new ServiceCollection()
            .AddLogging().AddSingleton(TimeProvider.System).AddGarageStackWebhooks().BuildServiceProvider();
        var hook = Hook();
        hook.Url = $"http://{receiver.LocalEndpoint}/hook";

        var result = await services.GetRequiredService<IWebhookSender>().SendAsync(hook, Payload(), ct);
        await answering;

        Assert.Equal(new WebhookResult(false, 307), result);
        Assert.False(target.Pending());
    }

    private static async Task AnswerOnceAsync(TcpListener listener, string answer, CancellationToken ct)
    {
        using var client = await listener.AcceptTcpClientAsync(ct);
        var stream = client.GetStream();
        var buffer = new byte[8192];
        var received = new StringBuilder();
        // The body is JSON, so the request is complete once its closing brace is in.
        while (!received.ToString().EndsWith('}'))
        {
            var read = await stream.ReadAsync(buffer, ct);
            if (read == 0) break;
            received.Append(Encoding.UTF8.GetString(buffer, 0, read));
        }
        await stream.WriteAsync(Encoding.ASCII.GetBytes(answer), ct);
    }

    // Home Assistant's key is in the address, so a log anyone may be asked to share must not have it.
    [Fact]
    public async Task Send_NoAnswer_IsWorthRetrying_AndTheLogHasTheHostOnly()
    {
        var log = new ListLogger<WebhookSender>();
        var sender = new WebhookSender(new FakeHttpClientFactory(new UnreachableHandler()), new FixedTimeProvider(Now), log);

        var result = await sender.SendAsync(Hook(), Payload(), TestContext.Current.CancellationToken);

        Assert.Equal(new WebhookResult(false, null), result);
        Assert.True(result.WorthRetrying);
        var line = Assert.Single(log.Lines);
        Assert.Contains("http://receiver-1.example could", line);
        Assert.DoesNotContain("secret-key", line);
        // The diagnostics go to a public issue, and the host is often someone's own domain.
        Assert.DoesNotContain("receiver-1", new DiagnosticsRedaction([]).Scrub(line));
    }

    [Theory]
    [InlineData(null, "http://ha.local/hook", null, "webhook.nameRequired")]
    [InlineData("HA", "ha.local/hook", null, "webhook.urlInvalid")]
    [InlineData("HA", "ftp://ha.local/hook", null, "webhook.urlInvalid")]
    [InlineData("HA", "file:///etc/passwd", null, "webhook.urlInvalid")]
    [InlineData("HA", "http://me:pass@ha.local/hook", null, "webhook.urlInvalid")]
    [InlineData("HA", "http://ha.local/hook", "no-such-type", "webhook.unknownCategory")]
    [InlineData("HA", "http://192.168.1.5:8123/api/webhook/x", "low-tyre", null)]
    public void Validate(string? name, string url, string? category, string? expected) =>
        Assert.Equal(expected, WebhookEndpoints.Validate(new(name, url, category is null ? null : [category]))?.Code);

    [Fact]
    public async Task Channel_SendsToThoseThatWantIt_AndKeepsHowItWent()
    {
        var sender = new ScriptedSender(_ => new(true, 204));
        await using var host = await ChannelHost.StartAsync(sender, Hook(1), Hook(2, NotificationCategories.LowTyre), Hook(3, NotificationCategories.Rdw));

        await host.DeliverAsync(NotificationCategories.LowTyre);
        await host.UntilAsync(async db => await db.Webhooks.CountAsync(w => w.LastAttemptAt != null) == 2);

        Assert.Equal([1, 2], sender.Sent.Select(s => s.Id).Order());
        Assert.Equal("FAKEVN00000000001", sender.Sent[0].Payload.Vin);
        // The same event for both, so a receiver behind both can tell.
        Assert.Single(sender.Sent.Select(s => s.Payload.Id).Distinct());
        await using var db = host.Database();
        Assert.True((await db.Webhooks.FindAsync([1], TestContext.Current.CancellationToken))!.LastDelivered);
    }

    [Fact]
    public async Task Channel_TriesAgainAFewTimes_WithTheSameEvent_ThenGivesUp()
    {
        var sender = new ScriptedSender(_ => new(false, null));
        await using var host = await ChannelHost.StartAsync(sender, Hook());

        await host.DeliverAsync(NotificationCategories.LowTyre);
        await host.UntilAsync(db => db.Webhooks.AnyAsync(w => w.LastAttemptAt != null));

        Assert.Equal(1 + WebhookChannel.RetryDelays.Count, sender.Sent.Count);
        Assert.Single(sender.Sent.Select(s => s.Payload.Id).Distinct());
        Assert.Equal(WebhookChannel.RetryDelays, host.Clock.Waits);
    }

    [Fact]
    public async Task Channel_ARefusal_IsNotTriedAgain()
    {
        var sender = new ScriptedSender(_ => new(false, 404));
        await using var host = await ChannelHost.StartAsync(sender, Hook());

        await host.DeliverAsync(NotificationCategories.LowTyre);
        await host.UntilAsync(db => db.Webhooks.AnyAsync(w => w.LastStatusCode == 404));

        Assert.Single(sender.Sent);
    }

    // A dead endpoint holds a delivery for ten seconds and more: neither whoever raised the
    // notification nor the next one may wait on it.
    [Fact]
    public async Task Channel_AnAddressThatHangs_HoldsUpNothing()
    {
        var never = new TaskCompletionSource<WebhookResult>();
        var sender = new ScriptedSender(id => new(true, 200)) { Hanging = { [1] = never.Task } };
        await using var host = await ChannelHost.StartAsync(sender, Hook(1), Hook(2));

        await host.DeliverAsync(NotificationCategories.LowTyre);
        await host.DeliverAsync(NotificationCategories.HighTyre);
        await host.UntilAsync(_ => Task.FromResult(sender.Sent.Count(s => s.Id == 2) == 2));

        never.SetResult(new(true, 200));
    }

    private static WebhookSender Sender(HttpMessageHandler handler) =>
        new(new FakeHttpClientFactory(handler), new FixedTimeProvider(Now), NullLogger<WebhookSender>.Instance);

    private sealed class UnreachableHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            throw new HttpRequestException($"Connection refused ({request.RequestUri})");
    }

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add($"{formatter(state, exception)} {exception}");
    }

    /// <summary>Answers per webhook, and keeps what it was asked to send.</summary>
    private sealed class ScriptedSender(Func<int, WebhookResult> answer) : IWebhookSender
    {
        private readonly Lock _gate = new();
        private readonly List<(int Id, WebhookPayload Payload)> _sent = [];

        public Dictionary<int, Task<WebhookResult>> Hanging { get; } = [];

        public IReadOnlyList<(int Id, WebhookPayload Payload)> Sent
        {
            get { lock (_gate) return [.. _sent]; }
        }

        public Task<WebhookResult> SendAsync(Webhook webhook, WebhookPayload payload, CancellationToken ct = default)
        {
            lock (_gate) _sent.Add((webhook.Id, payload));
            return Hanging.TryGetValue(webhook.Id, out var hanging) ? hanging : Task.FromResult(answer(webhook.Id));
        }
    }

    /// <summary>Lets every wait pass at once, and keeps how long each would have been.</summary>
    private sealed class HurriedClock : TimeProvider
    {
        public List<TimeSpan> Waits { get; } = [];

        public override DateTimeOffset GetUtcNow() => Now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Waits.Add(dueTime);
            return base.CreateTimer(callback, state, TimeSpan.Zero, period);
        }
    }

    /// <summary>The channel running as the Worker runs it, over an in-memory database of its own.</summary>
    private sealed class ChannelHost : IAsyncDisposable
    {
        private readonly ServiceProvider _services;
        private readonly WebhookChannel _channel;

        public HurriedClock Clock { get; } = new();

        private ChannelHost(IWebhookSender sender)
        {
            var name = Guid.NewGuid().ToString();
            _services = new ServiceCollection()
                .AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(name))
                .AddScoped<IWebhookRepository, WebhookRepository>()
                .AddScoped<IVehicleRepository, VehicleRepository>()
                .AddLogging()
                .BuildServiceProvider();
            _channel = new WebhookChannel(
                _services.GetRequiredService<IServiceScopeFactory>(), sender, Clock, NullLogger<WebhookChannel>.Instance);
        }

        public static async Task<ChannelHost> StartAsync(IWebhookSender sender, params Webhook[] webhooks)
        {
            var host = new ChannelHost(sender);
            await using (var db = host.Database())
            {
                db.Webhooks.AddRange(webhooks);
                db.Vehicles.Add(new Vehicle { Id = 7, Vin = "FAKEVN00000000001", Model = "MG4" });
                await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            }
            await host._channel.StartAsync(TestContext.Current.CancellationToken);
            return host;
        }

        public AppDbContext Database() => _services.CreateScope().ServiceProvider.GetRequiredService<AppDbContext>();

        public Task DeliverAsync(string category) => _channel.DeliverAsync(
            new(Guid.NewGuid(), "Title", "Body", category, 7, Now, 1, null), TestContext.Current.CancellationToken);

        public async Task UntilAsync(Func<AppDbContext, Task<bool>> happened)
        {
            for (var i = 0; i < 500; i++)
            {
                await using (var db = Database())
                    if (await happened(db)) return;
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }
            Assert.Fail("It did not happen within five seconds");
        }

        public async ValueTask DisposeAsync()
        {
            await _channel.StopAsync(CancellationToken.None);
            _channel.Dispose();
            await _services.DisposeAsync();
        }
    }
}
