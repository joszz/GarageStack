using System.Text.Json;
using GarageStack.Core.Configuration;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GarageStack.Tests;

/// <summary>The rule for whether a stored lookup may be used: switched on, and for the plate the car has now.</summary>
public sealed class RdwLookupsTests : ApiHostTests
{
    private static readonly FixedTimeProvider Time = new(new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));

    private static async Task<(RdwVehicleInfo? ForPlate, RdwVehicleInfo? Current)> ReadAsync(
        string? plateNow, string lookedUpPlate, bool found, bool enabled, CancellationToken ct)
    {
        await using var services = RdwTestServices.Build(new FakeRdwClient(), new RdwOptions { Enabled = enabled }, Time);
        var vehicle = await RdwTestServices.AddVehicleAsync(services, plateNow, ct);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.RdwVehicleInfos.Add(new RdwVehicleInfo { VehicleId = vehicle.Id, LicensePlate = lookedUpPlate, Found = found });
        await db.SaveChangesAsync(ct);

        var lookups = scope.ServiceProvider.GetRequiredService<RdwLookups>();
        return (await lookups.GetForPlateAsync(vehicle, ct), await lookups.GetCurrentAsync(vehicle, ct));
    }

    [Fact]
    public async Task ALookupForThePlateTheCarHas_IsUsed()
    {
        var (forPlate, current) = await ReadAsync("AB123C", "AB123C", found: true, enabled: true, TestContext.Current.CancellationToken);

        Assert.NotNull(forPlate);
        Assert.NotNull(current);
    }

    // The card says the RDW does not know the plate; nothing else has any use for that answer.
    [Fact]
    public async Task APlateTheRdwDoesNotKnow_IsOnlyThereForTheCard()
    {
        var (forPlate, current) = await ReadAsync("AB123C", "AB123C", found: false, enabled: true, TestContext.Current.CancellationToken);

        Assert.False(forPlate!.Found);
        Assert.Null(current);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("XY987Z", true)]
    [InlineData("AB123C", false)]
    public async Task ALookupForAnotherPlate_OrWhileSwitchedOff_IsNotUsed(string? plateNow, bool enabled)
    {
        var (forPlate, current) = await ReadAsync(plateNow, "AB123C", found: true, enabled, TestContext.Current.CancellationToken);

        Assert.Null(forPlate);
        Assert.Null(current);
    }

    // A lookup that was still running when its plate was cleared is saved after the clearing. Its
    // APK date stayed in every subscribed calendar.
    [Fact]
    public async Task TheCalendarFeed_DropsTheApk_OnceThePlateIsCleared_EvenWithALookupLeftBehind()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var link = await (await client.PostAsync("/api/calendar/link", null, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        var feed = $"/api/calendar/feed.ics?token={link.GetProperty("token").GetString()}";
        Assert.Contains("UID:apk-", await client.GetStringAsync(feed, ct));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var vehicles = scope.ServiceProvider.GetRequiredService<IVehicleRepository>();
            foreach (var vehicle in await vehicles.GetAllAsync(ct)) await vehicles.SetLicensePlateAsync(vehicle.Id, null, ct);
            Assert.True(await db.RdwVehicleInfos.AnyAsync(ct));
        }

        Assert.DoesNotContain("UID:apk-", await client.GetStringAsync(feed, ct));
    }

    [Theory]
    [InlineData("true", "false")]
    [InlineData("false", "true")]
    public async Task Features_SayWhatIsSwitchedOn(string rdw, string weather)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory(settings =>
        {
            settings["Rdw__Enabled"] = rdw;
            settings["Weather__Enabled"] = weather;
        });
        using var client = CreateClient(factory);
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, (await client.GetAsync("/api/features", ct)).StatusCode);
        await PasswordLoginAsync(client, ct);

        var features = await client.GetFromJsonAsync<Dictionary<string, bool>>("/api/features", ct);

        Assert.Equal(new() { ["rdw"] = bool.Parse(rdw), ["weather"] = bool.Parse(weather) }, features);
    }
}
