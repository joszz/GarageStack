using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using Microsoft.EntityFrameworkCore;

namespace GarageStack.Tests;

// The Api edits a schedule while the Worker claims its run: the version column decides, so a run
// is never claimed from a schedule that changed since it was read, and an edit is never lost.
public class ClimateScheduleRepositoryPostgresTests
{
    private static async Task<ClimateSchedule> AddScheduleAsync(AppDbContext db, CancellationToken ct)
    {
        var vehicle = new Vehicle { Vin = "FAKEVN00000000001" };
        db.Vehicles.Add(vehicle);
        await db.SaveChangesAsync(ct);
        return await new ClimateScheduleRepository(db).AddAsync(new ClimateSchedule
        {
            VehicleId = vehicle.Id,
            StartTime = new TimeOnly(7, 30),
            TimeZoneId = "Europe/Amsterdam",
            NextRunUtc = DateTime.UtcNow.AddMinutes(-1),
        }, ct);
    }

    [Fact]
    public async Task AClaim_OnAScheduleEditedSinceItWasRead_IsLeftForTheNextLook()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var schedule = await AddScheduleAsync(db, ct);

        await using var worker = database.CreateContext();
        var due = Assert.Single(await new ClimateScheduleRepository(worker).GetDueAsync(DateTime.UtcNow, ct));
        await using (var api = database.CreateContext())
            await new ClimateScheduleRepository(api).UpdateAsync(schedule.VehicleId, schedule.Id, s => s.TemperatureC = 23, ct);

        var claimed = await new ClimateScheduleRepository(worker).TryClaimAsync(due, s => s.NextRunUtc = null, ct);

        await using var check = database.CreateContext();
        var saved = await check.ClimateSchedules.SingleAsync(ct);
        Assert.False(claimed);
        Assert.Equal(23, saved.TemperatureC);
        Assert.NotNull(saved.NextRunUtc);
    }

    // Never announced, announced for an earlier run, and announced for this one: a null column
    // compares differently in SQL than in memory.
    [Fact]
    public async Task ARunIsUnannounced_UntilThatVeryRunWas()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var schedule = await AddScheduleAsync(db, ct);
        var now = new DateTime(2026, 10, 9, 5, 20, 0, DateTimeKind.Utc);
        var schedules = new ClimateScheduleRepository(db);
        async Task<int> CountAsync(DateTime? announced, DateTime next)
        {
            await schedules.UpdateAsync(schedule.VehicleId, schedule.Id,
                s => { s.NextRunUtc = next; s.AnnouncedRunUtc = announced; }, ct);
            return (await schedules.GetUnannouncedAsync(now, now.AddMinutes(15), ct)).Count;
        }

        Assert.Equal(1, await CountAsync(null, now.AddMinutes(10)));
        Assert.Equal(1, await CountAsync(now.AddDays(-1), now.AddMinutes(10)));
        Assert.Equal(0, await CountAsync(now.AddMinutes(10), now.AddMinutes(10)));
        Assert.Equal(0, await CountAsync(null, now.AddMinutes(16)));
        Assert.Equal(0, await CountAsync(null, now));
    }

    [Fact]
    public async Task AnEdit_RacingAClaim_IsAppliedOnTopOfIt()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);
        await using var db = database.CreateContext();
        var schedule = await AddScheduleAsync(db, ct);

        // The Api has the schedule loaded; the Worker claims the run before the Api saves its edit.
        await using var api = database.CreateContext();
        var stale = await api.ClimateSchedules.SingleAsync(ct);
        await using (var worker = database.CreateContext())
        {
            var due = Assert.Single(await new ClimateScheduleRepository(worker).GetDueAsync(DateTime.UtcNow, ct));
            Assert.True(await new ClimateScheduleRepository(worker).TryClaimAsync(due, s => s.LastRunOutcome = ClimateScheduleOutcome.Running, ct));
        }
        stale.TemperatureC = 25;
        stale.Version++;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => api.SaveChangesAsync(ct));
        api.ChangeTracker.Clear();

        await new ClimateScheduleRepository(api).UpdateAsync(schedule.VehicleId, schedule.Id, s => s.TemperatureC = 25, ct);

        await using var check = database.CreateContext();
        var saved = await check.ClimateSchedules.SingleAsync(ct);
        Assert.Equal((25, ClimateScheduleOutcome.Running), (saved.TemperatureC, saved.LastRunOutcome));
    }
}
