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

    public async Task<LiveTripLink> AddAsync(LiveTripLink link, CancellationToken ct = default)
    {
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
