using GarageStack.Core.Models;
using GarageStack.Data.Repositories;

namespace GarageStack.Tests;

// The list is ordered by an explicit rank in SQL, not by the stored text, so an other place never
// lands between home and work, and a place's purpose survives the round trip through PostgreSQL.
public class CommutePlaceRepositoryPostgresTests
{
    private static CommutePlace Place(int vehicleId, CommutePlaceKind kind, string? label, TripPurpose? purpose = null) => new()
    {
        VehicleId = vehicleId,
        Kind = kind,
        Label = label,
        Purpose = purpose,
        Latitude = 52.0,
        Longitude = 5.0,
    };

    [Fact]
    public async Task ListAsync_PutsHomeFirstThenWork_ThenTheOtherPlacesOldestFirst()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        var stranger = new Vehicle { Vin = "FAKEVN00000000002" };
        db.Vehicles.AddRange(vehicle, stranger);
        await db.SaveChangesAsync(ct);
        var repository = new CommutePlaceRepository(db);
        await repository.AddAsync(Place(vehicle.Id, CommutePlaceKind.Other, "Mum's house", TripPurpose.Private), ct);
        await repository.AddAsync(Place(vehicle.Id, CommutePlaceKind.Work, "Office"), ct);
        await repository.AddAsync(Place(stranger.Id, CommutePlaceKind.Home, "Not this car's"), ct);
        await repository.AddAsync(Place(vehicle.Id, CommutePlaceKind.Other, "Client", TripPurpose.Business), ct);
        await repository.AddAsync(Place(vehicle.Id, CommutePlaceKind.Home, null), ct);

        await using var check = database.CreateContext();
        var listed = await new CommutePlaceRepository(check).ListAsync(vehicle.Id, ct);

        Assert.Equal(
            [CommutePlaceKind.Home, CommutePlaceKind.Work, CommutePlaceKind.Other, CommutePlaceKind.Other],
            listed.Select(p => p.Kind));
        Assert.Equal(["Mum's house", "Client"], listed.Where(p => p.Kind == CommutePlaceKind.Other).Select(p => p.Label));
        Assert.Equal(
            [null, null, TripPurpose.Private, TripPurpose.Business],
            listed.Select(p => p.Purpose));
    }
}
