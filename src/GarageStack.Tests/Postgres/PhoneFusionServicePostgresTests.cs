using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using GarageStack.Worker.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

// The service over the real repository on PostgreSQL, where the Worker runs it: fusing a trip is a
// serializable transaction, which the in-memory provider cannot run.
public class PhoneFusionServicePostgresTests
{
    private static readonly DateTime Start = new(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Later = Start.AddHours(3);

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(Start.AddHours(1));
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Client : IDawarichClient
    {
        public int Calls { get; private set; }
        /// <summary>Thrown by every call while set.</summary>
        public DawarichException? Failure { get; set; }
        /// <summary>Thrown by the calls for trips starting at these times, before <see cref="Failure"/>.</summary>
        public Dictionary<DateTime, DawarichException> FailuresByTrip { get; } = [];
        /// <summary>Thrown for trips starting at this time, as nothing the client is known to throw.</summary>
        public DateTime? Surprise { get; set; }
        public DawarichHealth Health { get; set; } = DawarichHealth.Unreachable;

        public Task<IReadOnlyList<PhoneFix>> GetPointsAsync(DateTime from, DateTime to, CancellationToken ct)
        {
            Calls++;
            if (Surprise is { } at && from <= at && at <= to) throw new InvalidOperationException("Synthetic surprise");
            foreach (var (tripStart, failure) in FailuresByTrip)
                if (from <= tripStart && tripStart <= to) throw failure;
            if (Failure is not null) throw Failure;
            return Task.FromResult<IReadOnlyList<PhoneFix>>([.. new[] { Start, Later }.SelectMany(at => new PhoneFix[]
            {
                new(at, 52, 5, 5, 40, "fake-phone"),
                new(at.AddMinutes(1), 52.005, 5, 5, 40, "fake-phone"),
                new(at.AddMinutes(2), 52.01, 5, 5, 40, "fake-phone"),
            })]);
        }

        public Task<DawarichHealth> CheckAsync(CancellationToken ct) => Task.FromResult(Health);
        public Task<IReadOnlyList<PhoneTracker>> GetTrackersAsync(DateTime since, CancellationToken ct) => throw new NotSupportedException();
    }

    // One linked phone and a two-minute trip starting at each of the given times.
    private static async Task<(ServiceProvider Provider, PhoneFusionService Worker, Clock Clock, PostgresDatabase Database)> SetupAsync(
        Client client, CancellationToken ct, params DateTime[] trips) => await SetupAsync(client, new PhoneFusionState(), ct, trips);

    private static async Task<(ServiceProvider Provider, PhoneFusionService Worker, Clock Clock, PostgresDatabase Database)> SetupAsync(
        Client client, PhoneFusionState state, CancellationToken ct, params DateTime[] trips)
    {
        var database = await PostgresDatabase.CreateAsync(ct);
        var clock = new Clock();
        var services = new ServiceCollection().AddLogging();
        services.AddDbContext<AppDbContext>(o => o.UseNpgsql(database.ConnectionString));
        services.AddScoped<ITelemetryRepository, TelemetryRepository>();
        services.AddScoped<IPhoneFusionRepository, PhoneFusionRepository>();
        services.AddScoped<IPhonePositionRepository, PhonePositionRepository>();
        services.AddSingleton<IDawarichClient>(client);
        services.AddScoped<IVehicleDriverRepository, VehicleDriverRepository>();
        services.AddSingleton<IPushSender>(new FakePushSender());
        services.AddSingleton(WorkerLocalizer.Notifications());
        services.AddSingleton<TimeProvider>(clock);
        services.AddScoped<UnknownDriverAlert>();
        var provider = services.BuildServiceProvider();
        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Vehicles.Add(new() { Id = 1, Vin = "FAKEVN00000000001" });
            db.VehiclePhoneTrackers.Add(new() { VehicleId = 1, TrackerId = "fake-phone", CreatedAt = Start.AddDays(-1) });
            await db.SaveChangesAsync(ct);
            var repo = new TripRepository(db, new TelemetryRepository(db));
            await repo.SaveRecordedAsync(1, [.. trips.Select(at => new RecordedTrip(new(0, at, at.AddMinutes(2), 1, 2,
                [new(at, 52, 5, 40), new(at.AddMinutes(2), 52.01, 5, 40)]), null, null))], trips[^1].AddMinutes(3), ct);
        }
        var worker = new PhoneFusionService(NullLogger<PhoneFusionService>.Instance,
            provider.GetRequiredService<IServiceScopeFactory>(),
            new() { Url = "https://fake.invalid", ApiKey = "fake" }, state, clock);
        return (provider, worker, clock, database);
    }

    private static async Task<Dictionary<DateTime, Trip>> TripsAsync(ServiceProvider provider, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Trips.AsNoTracking()
            .ToDictionaryAsync(t => t.StartedAt, ct);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailureBacksOffAndRecoveryFusesWithoutEditing(bool badKey)
    {
        var ct = TestContext.Current.CancellationToken;
        var client = new Client { Failure = new("Synthetic failure", badKey) };
        var (provider, worker, clock, database) = await SetupAsync(client, ct, Start);
        await using var _ = database;
        await using var __ = provider;
        clock.Now = new(Start.AddMinutes(16));
        await worker.RunPassAsync(ct);
        Assert.Equal(0, client.Calls);
        clock.Now = new(Start.AddHours(1));
        await worker.RunPassAsync(ct);
        await worker.RunPassAsync(ct);
        Assert.Equal(1, client.Calls);
        clock.Now = clock.Now.AddMinutes(31);
        client.Failure = null;
        await worker.RunPassAsync(ct);
        Assert.Equal(2, client.Calls);
        var saved = Assert.Single((await TripsAsync(provider, ct)).Values);
        Assert.Equal(PhoneFusionOutcome.Fused, saved.PhoneFusion);
        Assert.Null(saved.EditedAt);
        Assert.Null(saved.OriginalPointsJson);
    }

    [Fact]
    public async Task AnInvalidAnswerFailsThatTripAndTheNextOneIsNotHeldUp()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = new Client();
        client.FailuresByTrip[Start] = new("Synthetic invalid data", retryable: false);
        var (provider, worker, clock, database) = await SetupAsync(client, ct, Start, Later);
        await using var _ = database;
        await using var __ = provider;
        clock.Now = new(Later.AddHours(1));

        await worker.RunPassAsync(ct);

        var trips = await TripsAsync(provider, ct);
        Assert.Equal(PhoneFusionOutcome.Failed, trips[Start].PhoneFusion);
        Assert.Equal(PhoneFusionOutcome.Fused, trips[Later].PhoneFusion);
    }

    [Fact]
    public async Task ATripThatKeepsFailingWhileDawarichIsUpIsSkippedThenGivenUp()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = new Client { Health = DawarichHealth.Ok };
        client.FailuresByTrip[Start] = new("Synthetic timeout");
        var (provider, worker, clock, database) = await SetupAsync(client, ct, Start, Later);
        await using var _ = database;
        await using var __ = provider;
        clock.Now = new(Later.AddHours(1));

        await worker.RunPassAsync(ct);
        var trips = await TripsAsync(provider, ct);
        Assert.Null(trips[Start].PhoneFusion);
        Assert.Equal(PhoneFusionOutcome.Fused, trips[Later].PhoneFusion);

        for (var pass = 1; pass < PhoneFusionService.MaxTripAttempts; pass++)
            await worker.RunPassAsync(ct);
        Assert.Equal(PhoneFusionOutcome.Failed, (await TripsAsync(provider, ct))[Start].PhoneFusion);
        Assert.Equal(PhoneFusionService.MaxTripAttempts + 1, client.Calls);
    }

    [Fact]
    public async Task AnOutageCountsAgainstNoTrip()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = new Client { Failure = new("Synthetic outage") };
        var (provider, worker, clock, database) = await SetupAsync(client, ct, Start);
        await using var _ = database;
        await using var __ = provider;
        clock.Now = new(Start.AddHours(1));

        for (var pass = 0; pass < PhoneFusionService.MaxTripAttempts + 2; pass++)
        {
            await worker.RunPassAsync(ct);
            clock.Now = clock.Now.AddMinutes(6);
        }

        Assert.Null(Assert.Single((await TripsAsync(provider, ct)).Values).PhoneFusion);
    }

    [Fact]
    public async Task ATripThatFailsForAReasonNobodyForesaw_HoldsUpNoOther_AndIsGivenUp()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = new Client { Surprise = Start };
        var (provider, worker, clock, database) = await SetupAsync(client, ct, Start, Later);
        await using var _ = database;
        await using var __ = provider;
        clock.Now = new(Later.AddHours(1));

        await worker.RunPassAsync(ct);
        var trips = await TripsAsync(provider, ct);
        Assert.Null(trips[Start].PhoneFusion);
        Assert.Equal(PhoneFusionOutcome.Fused, trips[Later].PhoneFusion);

        for (var pass = 1; pass < PhoneFusionService.MaxTripAttempts; pass++)
            await worker.RunPassAsync(ct);
        var failed = (await TripsAsync(provider, ct))[Start];
        Assert.Equal(PhoneFusionOutcome.Failed, failed.PhoneFusion);
        Assert.NotNull(failed.PhoneFusionAt);
    }

    // What the app shows: that it stands still, since when and why, and how many trips wait.
    [Fact]
    public async Task AnOutage_IsSaidWithItsReasonAndItsStart_UntilDawarichAnswers()
    {
        var ct = TestContext.Current.CancellationToken;
        var state = new PhoneFusionState();
        var client = new Client { Failure = new("Synthetic timeout", reason: DawarichException.Timeout) };
        var (provider, worker, clock, database) = await SetupAsync(client, state, ct, Start, Later);
        await using var _ = database;
        await using var __ = provider;
        var began = Later.AddHours(1);
        clock.Now = new(began);

        await worker.RunPassAsync(ct);
        Assert.Equal(new PhoneFusionPause(DawarichException.Timeout, began), state.Paused);

        // Refusing the key now, but still the same standstill.
        client.Failure = new("Synthetic refusal", badKey: true);
        clock.Now = clock.Now.AddMinutes(6);
        await worker.RunPassAsync(ct);
        Assert.Equal(new PhoneFusionPause(DawarichException.RefusedKey, began), state.Paused);
        await using (var scope = provider.CreateAsyncScope())
            Assert.Equal(2, await scope.ServiceProvider.GetRequiredService<IPhoneFusionRepository>()
                .CountPendingAsync(clock.Now.UtcDateTime, dawarich: true, ct));

        client.Failure = null;
        clock.Now = clock.Now.AddMinutes(31);
        await worker.RunPassAsync(ct);
        Assert.Null(state.Paused);
        Assert.All((await TripsAsync(provider, ct)).Values, t => Assert.Equal(PhoneFusionOutcome.Fused, t.PhoneFusion));
    }

    // Without Dawarich, a trip is fused from what the installed app sent from a phone in the car,
    // which needs no tracker linked. A trip the app sent nothing for is left alone.
    [Fact]
    public async Task TheAppsPositionsFuseATripWithoutDawarich()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = new Client();
        var (provider, _, clock, database) = await SetupAsync(client, ct, Start, Later);
        await using var _ = database;
        await using var __ = provider;
        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.VehiclePhoneTrackers.RemoveRange(db.VehiclePhoneTrackers);
            await db.SaveChangesAsync(ct);
            var positions = PhonePositionBatch.Parse(1, "fake-device-0001",
                [.. new[] { 0, 1, 2 }.Select(m => new PhonePositionInput(new(Start.AddMinutes(m)), 52 + 0.005 * m, 5, 5, 40))],
                Start.AddMinutes(3))!;
            await scope.ServiceProvider.GetRequiredService<IPhonePositionRepository>()
                .AddAsync(1, "fake-device-0001", positions, ct);
        }
        var worker = new PhoneFusionService(NullLogger<PhoneFusionService>.Instance,
            provider.GetRequiredService<IServiceScopeFactory>(), new(), new(), clock);
        clock.Now = new(Later.AddHours(1));

        await worker.RunPassAsync(ct);

        Assert.Equal(0, client.Calls);
        var trips = await TripsAsync(provider, ct);
        Assert.Equal(PhoneFusionOutcome.Fused, trips[Start].PhoneFusion);
        Assert.Contains("\"phone\"", trips[Start].PointsJson);
        Assert.Null(trips[Later].PhoneFusion);
    }
}
