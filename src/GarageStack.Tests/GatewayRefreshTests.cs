using GarageStack.Api.Services;
using GarageStack.Core.Configuration;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

/// <summary>
/// The gateway's refresh periods from GarageStack's own configuration: read from the variables,
/// kept within what is safe for the car, and handed to each car once, retained.
/// </summary>
public class GatewayRefreshTests
{
    private const string Account = "driver@example.com";
    private const string Vin = "FAKEVN00000000001";

    private static GatewayRefreshOptions FromVariables(params (string Name, string Value)[] variables) =>
        GatewayRefreshOptions.From(new ConfigurationBuilder()
            .AddGarageStackEnvironment(variables.ToDictionary(v => v.Name, v => (string?)v.Value))
            .Build());

    [Fact]
    public void NothingSet_SendsNothing()
    {
        var options = FromVariables(("GATEWAY_REFRESH_PARKED_SECONDS", " "));

        Assert.Empty(options.Settings);
        Assert.Empty(options.Messages(Account, Vin));
    }

    [Fact]
    public void EachVariable_BecomesItsRetainedSetTopic()
    {
        var options = FromVariables(
            ("GATEWAY_REFRESH_DRIVING_SECONDS", "45"),
            ("GATEWAY_REFRESH_PARKED_SECONDS", "43200"),
            ("GATEWAY_REFRESH_AFTER_SWITCH_OFF_SECONDS", "60"),
            ("GATEWAY_REFRESH_GRACE_SECONDS", "900"));

        Assert.Equal(
            [
                ($"saic/{Account}/vehicles/{Vin}/refresh/period/active/set", "45"),
                ($"saic/{Account}/vehicles/{Vin}/refresh/period/inActive/set", "43200"),
                ($"saic/{Account}/vehicles/{Vin}/refresh/period/afterShutdown/set", "60"),
                ($"saic/{Account}/vehicles/{Vin}/refresh/period/inActiveGrace/set", "900"),
            ],
            options.Messages(Account, Vin));
        Assert.All(options.Settings, setting => Assert.False(setting.Adjusted));
    }

    // A parked car asked every minute would drain its 12 V battery: outside Home Assistant's own
    // range the nearest end is sent, and the setting says so for the log.
    [Theory]
    [InlineData("GATEWAY_REFRESH_PARKED_SECONDS", "60", "3600")]
    [InlineData("GATEWAY_REFRESH_PARKED_SECONDS", "9999999", "432000")]
    [InlineData("GATEWAY_REFRESH_DRIVING_SECONDS", "5", "30")]
    [InlineData("GATEWAY_REFRESH_GRACE_SECONDS", "-1", "30")]
    public void AValueOutOfRange_IsBroughtToItsNearestEnd(string variable, string configured, string sent)
    {
        var options = FromVariables((variable, configured));

        Assert.Equal(sent, Assert.Single(options.Messages(Account, Vin)).Payload);
        Assert.True(Assert.Single(options.Settings).Adjusted);
    }

    [Fact]
    public void AnUnreadableValue_CountsAsUnset()
    {
        Assert.Empty(FromVariables(("GATEWAY_REFRESH_DRIVING_SECONDS", "often")).Settings);
    }

    [Fact]
    public async Task EachCar_GetsThePeriodsOnce_AndALaterCarGetsThemToo()
    {
        await using var services = Services();
        await AddCarAsync(services, Vin, Account);
        var broker = new RecordingPublisher();
        var publisher = Publisher(services, broker, ("GATEWAY_REFRESH_PARKED_SECONDS", "43200"));

        Assert.Equal(1, await publisher.PublishToNewCarsAsync(CancellationToken.None));
        Assert.Equal(0, await publisher.PublishToNewCarsAsync(CancellationToken.None));

        await AddCarAsync(services, "FAKEVN00000000002", Account);
        Assert.Equal(1, await publisher.PublishToNewCarsAsync(CancellationToken.None));

        Assert.Equal(
            [
                ($"saic/{Account}/vehicles/{Vin}/refresh/period/inActive/set", "43200"),
                ($"saic/{Account}/vehicles/FAKEVN00000000002/refresh/period/inActive/set", "43200"),
            ],
            broker.Published);
    }

    [Fact]
    public async Task ACarNotYetSeenUnderAnAccount_WaitsUntilItIs()
    {
        await using var services = Services();
        await AddCarAsync(services, Vin, saicUser: null);
        var broker = new RecordingPublisher();
        var publisher = Publisher(services, broker, ("GATEWAY_REFRESH_DRIVING_SECONDS", "60"));

        Assert.Equal(0, await publisher.PublishToNewCarsAsync(CancellationToken.None));
        Assert.Empty(broker.Published);
    }

    [Fact]
    public async Task ACarWhosePublishFailed_IsTriedAgain()
    {
        await using var services = Services();
        await AddCarAsync(services, Vin, Account);
        var broker = new RecordingPublisher { FailNext = true };
        var publisher = Publisher(services, broker, ("GATEWAY_REFRESH_DRIVING_SECONDS", "60"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => publisher.PublishToNewCarsAsync(CancellationToken.None));

        Assert.Equal(1, await publisher.PublishToNewCarsAsync(CancellationToken.None));
    }

    private static GatewayRefreshPublisher Publisher(
        ServiceProvider services, RecordingPublisher broker, params (string Name, string Value)[] variables) =>
        new(services.GetRequiredService<IServiceScopeFactory>(), broker, FromVariables(variables),
            NullLogger<GatewayRefreshPublisher>.Instance);

    private static ServiceProvider Services()
    {
        var root = new InMemoryDatabaseRoot();
        var name = Guid.NewGuid().ToString();
        return new ServiceCollection()
            .AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(name, root))
            .AddScoped<IVehicleRepository, VehicleRepository>()
            .BuildServiceProvider();
    }

    private static async Task AddCarAsync(ServiceProvider services, string vin, string? saicUser)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Vehicles.Add(new Vehicle { Vin = vin, SaicUser = saicUser });
        await db.SaveChangesAsync();
    }

    private sealed class RecordingPublisher : IRetainedMqttPublisher
    {
        public List<(string Topic, string Payload)> Published { get; } = [];

        public bool FailNext { get; set; }

        public Task PublishRetainedAsync(string topic, string payload, CancellationToken ct = default)
        {
            if (FailNext)
            {
                FailNext = false;
                throw new InvalidOperationException("MQTT broker not reachable");
            }

            Published.Add((topic, payload));
            return Task.CompletedTask;
        }
    }
}
