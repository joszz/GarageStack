using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace GarageStack.Data.Repositories;

public class ClimateRunRepository(AppDbContext db) : IClimateRunRepository
{
    // A run is written by one person and one Worker, so a save is rarely beaten more than once.
    private const int MaxAttempts = 3;

    public Task<ClimateRun?> GetAsync(int vehicleId, CancellationToken ct = default) =>
        db.ClimateRuns.AsNoTracking().FirstOrDefaultAsync(r => r.VehicleId == vehicleId, ct);

    public async Task<ClimateRun> StartAsync(ClimateRun run, CancellationToken ct = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            // One save, so the old run goes and the new one comes in a single transaction.
            var previous = await db.ClimateRuns.FirstOrDefaultAsync(r => r.VehicleId == run.VehicleId, ct);
            if (previous is not null) db.ClimateRuns.Remove(previous);
            db.ClimateRuns.Add(run);
            try
            {
                await db.SaveChangesAsync(ct);
                return run;
            }
            catch (DbUpdateException) when (attempt < MaxAttempts)
            {
                // Another start (or a Worker save) beat this one to the car's row.
                db.ChangeTracker.Clear();
                run.Id = 0;
            }
        }
    }

    public async Task<ClimateRun?> UpdateAsync(
        int vehicleId, Func<ClimateRun, bool> change, int? runId = null, CancellationToken ct = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            var run = await db.ClimateRuns.FirstOrDefaultAsync(r => r.VehicleId == vehicleId, ct);
            if (run is null || (runId is { } id && run.Id != id)) return null;
            if (!change(run)) return run;

            run.Version++;
            try
            {
                await db.SaveChangesAsync(ct);
                return run;
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxAttempts)
            {
                db.ChangeTracker.Clear();
            }
        }
    }

    public async Task<IReadOnlyList<ClimateRun>> ListActiveAsync(CancellationToken ct = default) =>
        await db.ClimateRuns.AsNoTracking()
            .Include(r => r.Vehicle)
            .Where(r => r.EndedAt == null)
            .ToListAsync(ct);
}
