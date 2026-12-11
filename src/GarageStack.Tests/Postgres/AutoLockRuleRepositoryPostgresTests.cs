using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using Microsoft.EntityFrameworkCore;

namespace GarageStack.Tests;

// The Api saves the rule while the Worker claims a lock: the version column decides, so a lock is
// never claimed from a rule that changed since it was read, and a setting is never lost.
public class AutoLockRuleRepositoryPostgresTests
{
    private static readonly DateTime ParkedAt = new(2026, 12, 11, 17, 0, 0, DateTimeKind.Utc);

    private static async Task<int> AddVehicleAsync(AppDbContext db, CancellationToken ct)
    {
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001", LastParkedAt = ParkedAt };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        return vehicle.Id;
    }

    [Fact]
    public async Task TheFirstSave_MakesTheRule_AndTheNextChangesIt()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicleId = await AddVehicleAsync(db, ct);

        await new AutoLockRuleRepository(db).SaveAsync(vehicleId, r => r.Enabled = true, ct);
        await using (var other = database.CreateContext())
            await new AutoLockRuleRepository(other).SaveAsync(vehicleId, r => r.DelayMinutes = 10, ct);

        await using var check = database.CreateContext();
        var saved = await check.AutoLockRules.SingleAsync(ct);
        Assert.True(saved.Enabled);
        Assert.Equal(10, saved.DelayMinutes);
        Assert.Equal(AutoLockLimits.DefaultPhoneDistanceMeters, saved.PhoneDistanceMeters);
    }

    [Fact]
    public async Task OnlyTheSwitchedOnRules_AreWatched_WithTheirCar()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var on = await AddVehicleAsync(db, ct);
        db.Vehicles.Add(new Vehicle { Vin = "FAKEVN00000000002" });
        await db.SaveChangesAsync(ct);
        var off = (await db.Vehicles.SingleAsync(v => v.Vin == "FAKEVN00000000002", ct)).Id;
        var repo = new AutoLockRuleRepository(db);
        await repo.SaveAsync(on, r => r.Enabled = true, ct);
        await repo.SaveAsync(off, r => r.Enabled = false, ct);

        await using var worker = database.CreateContext();
        var watched = Assert.Single(await new AutoLockRuleRepository(worker).GetEnabledAsync(ct));

        Assert.Equal(on, watched.Id);
        Assert.True(watched.AutoLock?.Enabled);
    }

    [Fact]
    public async Task AClaim_OnARuleSavedSinceItWasRead_IsLeftForTheNextPass()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicleId = await AddVehicleAsync(db, ct);
        await new AutoLockRuleRepository(db).SaveAsync(vehicleId, r => r.Enabled = true, ct);

        await using var worker = database.CreateContext();
        var read = Assert.Single(await new AutoLockRuleRepository(worker).GetEnabledAsync(ct)).AutoLock!;
        await using (var api = database.CreateContext())
            await new AutoLockRuleRepository(api).SaveAsync(vehicleId, r => r.DelayMinutes = 20, ct);

        var claimed = await new AutoLockRuleRepository(worker).TryClaimAsync(read, r => r.HandledParkedAt = ParkedAt, ct);

        await using var check = database.CreateContext();
        var saved = await check.AutoLockRules.SingleAsync(ct);
        Assert.False(claimed);
        Assert.Null(saved.HandledParkedAt);
        Assert.Equal(20, saved.DelayMinutes);
    }

    [Fact]
    public async Task TwoClaims_ForOneParking_OnlyOneWins()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var vehicleId = await AddVehicleAsync(db, ct);
        await new AutoLockRuleRepository(db).SaveAsync(vehicleId, r => r.Enabled = true, ct);

        await using var first = database.CreateContext();
        await using var second = database.CreateContext();
        var readFirst = Assert.Single(await new AutoLockRuleRepository(first).GetEnabledAsync(ct)).AutoLock!;
        var readSecond = Assert.Single(await new AutoLockRuleRepository(second).GetEnabledAsync(ct)).AutoLock!;

        var won = await new AutoLockRuleRepository(first).TryClaimAsync(readFirst, r => r.HandledParkedAt = ParkedAt, ct);
        var lost = await new AutoLockRuleRepository(second).TryClaimAsync(readSecond, r => r.HandledParkedAt = ParkedAt, ct);

        Assert.True(won);
        Assert.False(lost);
    }
}
