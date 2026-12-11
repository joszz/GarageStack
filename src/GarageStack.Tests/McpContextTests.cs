using GarageStack.Api.Mcp;
using GarageStack.Core.Configuration;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol;

namespace GarageStack.Tests;

public class McpContextTests
{
    private const string FirstVin = "FAKEVN00000000001";
    private const string SecondVin = "FAKEVN00000000002";

    // 2026-12-09 23:30 UTC is already the 10th in Amsterdam.
    private static readonly FixedTimeProvider Clock = new(new DateTimeOffset(2026, 12, 9, 23, 30, 0, TimeSpan.Zero));

    private static async Task<McpContext> ContextWithAsync(params string[] vins)
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.Vehicles.AddRange(vins.Select(v => new Vehicle { Vin = v }));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return new McpContext(new VehicleRepository(db), VehicleDefaults.Default, Clock);
    }

    [Fact]
    public async Task WithOneCar_TheVinMayBeLeftOut()
    {
        var context = await ContextWithAsync(FirstVin);

        var vehicle = await context.VehicleAsync(null, TestContext.Current.CancellationToken);

        Assert.Equal(FirstVin, vehicle.Vin);
    }

    [Fact]
    public async Task AVin_IsFoundWhateverItsCaseAndSpaces()
    {
        var context = await ContextWithAsync(FirstVin, SecondVin);

        var vehicle = await context.VehicleAsync($"  {SecondVin.ToLowerInvariant()} ", TestContext.Current.CancellationToken);

        Assert.Equal(SecondVin, vehicle.Vin);
    }

    [Fact]
    public async Task WithSeveralCars_LeavingTheVinOut_NamesTheVinsToChooseFrom()
    {
        var context = await ContextWithAsync(FirstVin, SecondVin);

        var error = await Assert.ThrowsAsync<McpException>(() => context.VehicleAsync(null, TestContext.Current.CancellationToken));

        Assert.Contains(FirstVin, error.Message);
        Assert.Contains(SecondVin, error.Message);
    }

    [Fact]
    public async Task AnUnknownVin_PointsToListVehicles()
    {
        var context = await ContextWithAsync(FirstVin);

        var error = await Assert.ThrowsAsync<McpException>(() => context.VehicleAsync(SecondVin, TestContext.Current.CancellationToken));

        Assert.Contains("list_vehicles", error.Message);
    }

    [Fact]
    public async Task APeriod_IsWholeLocalDays_EndingTodayInItsZone()
    {
        var context = await ContextWithAsync(FirstVin);

        var period = context.Period(null, null, "Europe/Amsterdam", defaultDays: 7, maxDays: 30);

        Assert.Equal(new DateOnly(2026, 12, 10), period.Today);
        Assert.Equal(new DateOnly(2026, 12, 4), period.First);
        Assert.Equal(7, period.Days);
        Assert.Equal(new DateTime(2026, 12, 3, 23, 0, 0, DateTimeKind.Utc), period.Utc.Start);
        Assert.Equal(new DateTime(2026, 12, 10, 23, 0, 0, DateTimeKind.Utc), period.Utc.End);
        Assert.Equal(TimeSpan.FromHours(1), period.Local(new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc)).Offset);
    }

    [Fact]
    public async Task APeriod_IsCutToItsLastDays_AndRefusedWhenInverted()
    {
        var context = await ContextWithAsync(FirstVin);

        var cut = context.Period("2026-01-01", "2026-12-01", "Europe/Amsterdam", defaultDays: 7, maxDays: 30);

        Assert.Equal(new DateOnly(2026, 11, 2), cut.First);
        Assert.Equal(new DateOnly(2026, 12, 1), cut.Last);
        Assert.Throws<McpException>(() => context.Period("2026-12-05", "2026-12-01", null, 7, 30));
        Assert.Throws<McpException>(() => context.Period(null, null, "Mars/Olympus", 7, 30));
    }

    [Theory]
    [InlineData("2026-12-01")]
    [InlineData("2026-12-01T00:00:00Z")]
    [InlineData(" 2026-12-01 08:00 ")]
    public void ADay_IsReadLeniently(string text)
    {
        Assert.Equal(new DateOnly(2026, 12, 1), McpContext.ParseDay(text, "from"));
    }

    [Fact]
    public void ADayThatIsNoDate_SaysTheFormat()
    {
        var error = Assert.Throws<McpException>(() => McpContext.ParseDay("last week", "from"));

        Assert.Contains("yyyy-MM-dd", error.Message);
        Assert.Null(McpContext.ParseDay(null, "from"));
    }
}
