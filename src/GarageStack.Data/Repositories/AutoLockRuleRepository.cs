using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data.Extensions;
using Microsoft.EntityFrameworkCore;

namespace GarageStack.Data.Repositories;

public class AutoLockRuleRepository(AppDbContext db) : IAutoLockRuleRepository
{
    // A rule is written by one person and one Worker, so a save is rarely beaten more than once.
    private const int MaxAttempts = 3;

    public Task<AutoLockRule?> GetAsync(int vehicleId, CancellationToken ct = default) =>
        db.AutoLockRules.AsNoTracking().FirstOrDefaultAsync(r => r.VehicleId == vehicleId, ct);

    // Loads the rule (or makes it), applies the change and saves it. When the other process saved
    // it in between, or made it first, the save fails and starts over from that save.
    public async Task<AutoLockRule> SaveAsync(int vehicleId, Action<AutoLockRule> change, CancellationToken ct = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            var rule = await db.AutoLockRules.FirstOrDefaultAsync(r => r.VehicleId == vehicleId, ct);
            if (rule is null)
            {
                rule = new AutoLockRule { VehicleId = vehicleId };
                db.AutoLockRules.Add(rule);
            }

            change(rule);
            rule.Version++;
            try
            {
                await db.SaveChangesAsync(ct);
                return rule;
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxAttempts)
            {
                db.ChangeTracker.Clear();
            }
            catch (DbUpdateException ex) when (attempt < MaxAttempts && ex.IsUniqueViolation())
            {
                db.ChangeTracker.Clear();
            }
        }
    }

    public async Task<IReadOnlyList<Vehicle>> GetEnabledAsync(CancellationToken ct = default) =>
        await db.Vehicles.AsNoTracking()
            .Include(v => v.AutoLock)
            .Where(v => v.AutoLock != null && v.AutoLock.Enabled)
            .OrderBy(v => v.Id)
            .ToListAsync(ct);

    public async Task<bool> TryClaimAsync(AutoLockRule read, Action<AutoLockRule> claim, CancellationToken ct = default)
    {
        // Claimed only as it was read: a change since then leaves the lock to the next pass.
        var rule = await db.AutoLockRules.FirstOrDefaultAsync(r => r.VehicleId == read.VehicleId, ct);
        if (rule is null || rule.Version != read.Version) return false;

        claim(rule);
        rule.Version++;
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Saved between the read above and this write.
            db.ChangeTracker.Clear();
            return false;
        }
    }
}
