using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace GarageStack.Data.Repositories;

public sealed class LiveTripLinkRepository(AppDbContext db) : ILiveTripLinkRepository
{
    public async Task<IReadOnlyList<LiveTripLink>> ListOpenAsync(int vehicleId, DateTime now, CancellationToken ct = default) =>
        await db.LiveTripLinks.AsNoTracking()
            .Where(l => l.VehicleId == vehicleId && l.StoppedAt == null && l.ExpiresAt > now)
            .OrderByDescending(l => l.CreatedAt)
            .ToListAsync(ct);

    public Task<LiveTripLink?> FindByHashAsync(string tokenHash, CancellationToken ct = default) =>
        db.LiveTripLinks.AsNoTracking().FirstOrDefaultAsync(l => l.TokenHash == tokenHash, ct);

    public async Task<LiveTripLink> AddAsync(LiveTripLink link, DateTime forgetBefore, CancellationToken ct = default)
    {
        // A car has a handful at most, so loading them works on every provider, the demo's in-memory
        // one included, which runs no bulk delete.
        db.LiveTripLinks.RemoveRange(await db.LiveTripLinks
            .Where(l => l.VehicleId == link.VehicleId && l.ExpiresAt < forgetBefore)
            .ToListAsync(ct));
        db.LiveTripLinks.Add(link);
        await db.SaveChangesAsync(ct);
        return link;
    }

    public async Task<bool> StopAsync(int vehicleId, int id, DateTime now, CancellationToken ct = default)
    {
        var link = await db.LiveTripLinks.FirstOrDefaultAsync(l => l.VehicleId == vehicleId && l.Id == id, ct);
        if (link is null) return false;
        link.StoppedAt ??= now;
        await db.SaveChangesAsync(ct);
        return true;
    }
}
