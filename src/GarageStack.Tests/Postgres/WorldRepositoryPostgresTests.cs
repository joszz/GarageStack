using GarageStack.Core.Models;
using GarageStack.Data.Repositories;
using Microsoft.EntityFrameworkCore;

namespace GarageStack.Tests;

// The arrays, the enums stored by name and the bytes of a photo have to come back from PostgreSQL
// as they went in, and a trace is replaced rather than added twice.
public class WorldRepositoryPostgresTests
{
    [Fact]
    public async Task WhatMyWorldKeeps_SurvivesTheRoundTrip()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        var stranger = new Vehicle { Vin = "FAKEVN00000000002" };
        db.Vehicles.AddRange(vehicle, stranger);
        await db.SaveChangesAsync(ct);
        var repository = new WorldRepository(db);
        var now = new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);

        TripTrace Trace(long trip, string stamp, params long[] cells) => new()
        {
            VehicleId = vehicle.Id,
            TripId = trip,
            Stamp = stamp,
            Cells = cells,
            HighestM = 812.5,
            Route = [52.1, 4.9],
        };
        await repository.SaveTracesAsync(vehicle.Id, [Trace(7, "OLD", 1, -2), Trace(8, "KEEP", 3)], ct);
        await repository.SaveTracesAsync(vehicle.Id, [Trace(7, "NEW", 5, -6, 7)], ct);
        await repository.DeleteTracesAsync(vehicle.Id, [8], ct);

        await repository.AddAreasAsync([
            new TownArea { TownKey = "NL|NH|Zaandam", Name = "Zaandam", OutlineJson = "[[[1,2]]]", FetchedAt = now },
            new TownArea { IsBox = true, FetchedAt = now, ExpiresAt = now.AddDays(1) },
        ], now, ct);
        var photo = await repository.AddPhotoAsync(
            new WorldPhoto { VehicleId = vehicle.Id, ContentType = "image/jpeg", Content = [1, 2, 3], CreatedAt = now }, ct);
        await repository.ChangeMarkAsync(vehicle.Id, "NL|NH|Zaandam", m => m.Kind = TownVisitKind.Visit, ct);
        await repository.ChangeMarkAsync(vehicle.Id, "NL|NH|Zaandam", m => m.PhotoId = photo.Id, ct);
        await repository.ChangeKeepsakeAsync(vehicle.Id, 7, k => (k.Style, k.IsLeftOut) = (StampStyle.Coast, true), ct);
        await repository.AddCollectionAsync(new TownCollection { VehicleId = vehicle.Id, Name = "North", TownKeys = ["NL|NH|Zaandam"] }, ct);

        await using var check = database.CreateContext();
        var read = new WorldRepository(check);
        var trace = Assert.Single(await read.ListTracesAsync(vehicle.Id, ct));
        Assert.Equal(("NEW", 812.5), (trace.Stamp, trace.HighestM));
        Assert.Equal([5, -6, 7], trace.Cells);
        Assert.Equal([52.1, 4.9], trace.Route);
        var mark = Assert.Single(await read.ListMarksAsync(vehicle.Id, ct));
        Assert.Equal((TownVisitKind.Visit, photo.Id), (mark.Kind, mark.PhotoId));
        var keepsake = Assert.Single(await read.ListKeepsakesAsync(vehicle.Id, ct));
        Assert.Equal((StampStyle.Coast, true), (keepsake.Style, keepsake.IsLeftOut));
        Assert.Equal(["NL|NH|Zaandam"], Assert.Single(await read.ListCollectionsAsync(vehicle.Id, ct)).TownKeys);
        Assert.Equal([1, 2, 3], (await read.GetPhotoAsync(vehicle.Id, photo.Id, ct))!.Content);
        // Another car sees none of it.
        Assert.Null(await read.GetPhotoAsync(stranger.Id, photo.Id, ct));
        Assert.Empty(await read.ListTracesAsync(stranger.Id, ct));

        // The answer "no town here" ends; the town stays.
        Assert.Equal(2, (await read.ListAreasAsync(now, ct)).Count);
        Assert.Equal("Zaandam", Assert.Single(await read.ListAreasAsync(now.AddDays(2), ct)).Name);
        await read.AddAreasAsync([], now.AddDays(2), ct);
        Assert.Equal(1, await check.TownAreas.CountAsync(ct));

        // And a car that goes takes its own things along, not the towns.
        check.Vehicles.Remove(await check.Vehicles.SingleAsync(v => v.Id == vehicle.Id, ct));
        await check.SaveChangesAsync(ct);
        Assert.Equal((0, 0, 1), (await check.TripTraces.CountAsync(ct), await check.WorldPhotos.CountAsync(ct), await check.TownAreas.CountAsync(ct)));
    }
}
