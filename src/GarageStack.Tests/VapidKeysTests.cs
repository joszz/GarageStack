using System.Net;
using GarageStack.Core.Configuration;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using GarageStack.Data.Services;
using GarageStack.Worker.Services;
using Lib.Net.Http.WebPush.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

/// <summary>The keys push notifications are signed with: the deployment's own, or the pair made here.</summary>
public sealed class VapidKeysTests : IDisposable
{
    private const string Subject = "https://garagestack.example";

    private readonly RecordingLogger<VapidKeys> _logger = new();
    private readonly ServiceProvider _services;

    public VapidKeysTests()
    {
        var root = new InMemoryDatabaseRoot();
        var name = Guid.NewGuid().ToString();
        _services = new ServiceCollection()
            .AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(name, root))
            .AddScoped<IPushKeyRepository, PushKeyRepository>()
            .AddScoped<IPushSubscriptionRepository, PushSubscriptionRepository>()
            .BuildServiceProvider();
    }

    public void Dispose() => _services.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // One per process: the API and the Worker each have their own, over the same database.
    private VapidKeys Keys(string? publicKey = null, string? privateKey = null) => new(
        new VapidOptions { PublicKey = publicKey, PrivateKey = privateKey, Subject = Subject },
        _services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System, _logger);

    private async Task<List<PushKeyPair>> StoredAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().PushKeyPairs.AsNoTracking().ToListAsync(Ct);
    }

    [Fact]
    public void ANewPair_IsOneTheWebPushLibraryTakes()
    {
        var pair = PushKeyPair.Create(DateTime.UtcNow);

        // Checks the shape of both: a 65 byte point and a 32 byte scalar.
        using var authentication = new VapidAuthentication(pair.PublicKey, pair.PrivateKey) { Subject = Subject };
        Assert.Equal(87, pair.PublicKey.Length);
        Assert.Equal(43, pair.PrivateKey.Length);
        Assert.NotEqual(pair.PrivateKey, PushKeyPair.Create(DateTime.UtcNow).PrivateKey);
    }

    [Fact]
    public async Task WithoutKeys_APairIsMadeOnce_AndTheWorkerFindsTheSame()
    {
        Assert.Null(await Keys().GetAsync(Ct));

        await Keys().EnsureAsync(Ct);
        await Keys().EnsureAsync(Ct);

        var stored = Assert.Single(await StoredAsync());
        var worker = await Keys().GetAsync(Ct);
        Assert.Equal((stored.PublicKey, stored.PrivateKey, Subject), (worker?.PublicKey, worker?.PrivateKey, worker?.Subject));
        Assert.DoesNotContain(_logger.Entries, e => e.Message.Contains(stored.PrivateKey));
    }

    [Fact]
    public async Task TheDeploymentsOwnKeys_Win_AndNothingIsStored()
    {
        var keys = Keys("public", "private");

        await keys.EnsureAsync(Ct);

        Assert.Equal("public", (await keys.GetAsync(Ct))?.PublicKey);
        Assert.Empty(await StoredAsync());
    }

    [Fact]
    public async Task HalfAPair_IsSaidInTheLog_AndNotUsed()
    {
        var keys = Keys("public");

        await keys.EnsureAsync(Ct);

        Assert.NotEqual("public", (await keys.GetAsync(Ct))?.PublicKey);
        Assert.Contains(_logger.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("VAPID_PRIVATE_KEY"));
    }

    [Fact]
    public async Task WhenTheDatabaseRefuses_TheApiStartsAllTheSame()
    {
        var keys = new VapidKeys(new VapidOptions(), new FakeServiceScopeFactory(), TimeProvider.System, _logger);

        await keys.EnsureAsync(Ct);

        Assert.Contains(_logger.Entries, e => e.Level == LogLevel.Warning);
    }

    private sealed class PushService : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            lock (Requests) Requests.Add(request);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created));
        }
    }

    // The Worker can be up before the API has made the keys: it must not stay without them.
    [Fact]
    public async Task AWorkerStartedBeforeTheKeysWereMade_PushesOnceTheyAre()
    {
        await using (var scope = _services.CreateAsyncScope())
        {
            var browser = PushKeyPair.Create(DateTime.UtcNow);
            await scope.ServiceProvider.GetRequiredService<IPushSubscriptionRepository>().UpsertAsync(
                "https://push.example/abc", browser.PublicKey, "AAAAAAAAAAAAAAAAAAAAAA", null, null, null, Ct);
        }
        var service = new PushService();
        using var channel = new WebPushChannel(
            NullLogger<WebPushChannel>.Instance, _services.GetRequiredService<IServiceScopeFactory>(), Keys(),
            new FakeHttpClientFactory(new HttpClient(service)), WorkerLocalizer.Notifications());
        var notification = new OutgoingNotification(
            Guid.NewGuid(), "Low tyre", "Front left", null, null, DateTimeOffset.UtcNow, 1, null);

        await channel.DeliverAsync(notification, Ct);
        Assert.Empty(service.Requests);

        await Keys().EnsureAsync(Ct);
        await channel.DeliverAsync(notification, Ct);

        var request = Assert.Single(service.Requests);
        Assert.Contains((await StoredAsync()).Single().PublicKey, request.Headers.Authorization!.ToString());
    }
}
