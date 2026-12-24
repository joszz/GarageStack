using System.Text.Json;
using GarageStack.Api.Endpoints;
using GarageStack.Core.Models;
using GarageStack.Data.Repositories;

namespace GarageStack.Tests;

// The page sends the day a service was done without a time or zone ("2026-12-24"). PostgreSQL's
// timestamps take only UTC, which the in-memory database does not mind either way.
public class MaintenanceRepositoryPostgresTests
{
    private static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Web)!;

    [Fact]
    public async Task AServiceDaySentWithoutAZone_IsSaved_AndMovesTheItemsBaseline()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        var repository = new MaintenanceRepository(db);

        var create = Read<CreateMaintenanceItemRequest>("""{"name":"Oil change","intervalMonths":12,"lastServiceDate":"2025-12-20"}""");
        var item = await repository.AddAsync(MaintenanceEndpoints.NewItem(vehicle.Id, create), ct);
        var log = Read<LogMaintenanceServiceRequest>("""{"performedAt":"2026-12-24","odometerKm":1200}""");
        var logged = await repository.LogServiceAsync(vehicle.Id, item.Id, MaintenanceEndpoints.NewLogEntry(log), ct);

        var day = new DateTime(2026, 12, 24, 0, 0, 0, DateTimeKind.Utc);
        Assert.Equal(day, logged!.Entry.PerformedAt);
        Assert.Equal(day, logged.Item.LastServiceDate);
    }
}
