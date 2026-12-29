using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data.Extensions;
using Microsoft.EntityFrameworkCore;

namespace GarageStack.Data.Repositories;

public class WorldRepository(AppDbContext db) : IWorldRepository
{
    public async Task<IReadOnlyList<TripTrace>> ListTracesAsync(int vehicleId, CancellationToken ct = default) =>
        await db.TripTraces.AsNoTracking().Where(t => t.VehicleId == vehicleId).ToListAsync(ct);

    public async Task SaveTracesAsync(int vehicleId, IReadOnlyList<TripTrace> traces, CancellationToken ct = default)
    {
        var ids = traces.Select(t => t.TripId).ToList();
        var saved = await db.TripTraces.Where(t => t.VehicleId == vehicleId && ids.Contains(t.TripId)).ToDictionaryAsync(t => t.TripId, ct);
        foreach (var trace in traces)
        {
            if (saved.TryGetValue(trace.TripId, out var old)) db.Entry(old).CurrentValues.SetValues(trace);
            else db.TripTraces.Add(trace);
        }
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    public async Task DeleteTracesAsync(int vehicleId, IReadOnlyCollection<long> tripIds, CancellationToken ct = default)
    {
        db.TripTraces.RemoveRange(await db.TripTraces.Where(t => t.VehicleId == vehicleId && tripIds.Contains(t.TripId)).ToListAsync(ct));
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<TownArea>> ListAreasAsync(DateTime now, CancellationToken ct = default) =>
        await db.TownAreas.AsNoTracking().Where(a => a.ExpiresAt == null || a.ExpiresAt > now).OrderBy(a => a.Id).ToListAsync(ct);

    public async Task AddAreasAsync(IReadOnlyList<TownArea> areas, DateTime now, CancellationToken ct = default)
    {
        db.TownAreas.RemoveRange(await db.TownAreas.Where(a => a.ExpiresAt != null && a.ExpiresAt <= now).ToListAsync(ct));
        db.TownAreas.AddRange(areas);
        await db.SaveChangesAsync(ct);
    }

    public async Task SetCoastalAsync(int areaId, bool isCoastal, CancellationToken ct = default)
    {
        if (await db.TownAreas.FindAsync([areaId], ct) is not { } area) return;
        area.IsCoastal = isCoastal;
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<TownMark>> ListMarksAsync(int vehicleId, CancellationToken ct = default) =>
        await db.TownMarks.AsNoTracking().Where(m => m.VehicleId == vehicleId).OrderBy(m => m.Id).ToListAsync(ct);

    public async Task<TownMark> ChangeMarkAsync(int vehicleId, string townKey, Action<TownMark> change, CancellationToken ct = default)
    {
        TownMark mark = null!;
        // A note and a photo saved at the same moment may both be the town's first mark.
        await db.RetryOnceOnUniqueViolationAsync(async () =>
        {
            if (await db.TownMarks.FirstOrDefaultAsync(m => m.VehicleId == vehicleId && m.TownKey == townKey, ct) is { } saved) mark = saved;
            else db.TownMarks.Add(mark = new TownMark { VehicleId = vehicleId, TownKey = townKey });
            change(mark);
            await db.SaveChangesAsync(ct);
        });
        return mark;
    }

    public async Task<IReadOnlyList<TownCollection>> ListCollectionsAsync(int vehicleId, CancellationToken ct = default) =>
        await db.TownCollections.AsNoTracking().Where(c => c.VehicleId == vehicleId).OrderBy(c => c.Id).ToListAsync(ct);

    public async Task<TownCollection> AddCollectionAsync(TownCollection collection, CancellationToken ct = default)
    {
        db.TownCollections.Add(collection);
        await db.SaveChangesAsync(ct);
        return collection;
    }

    public async Task<TownCollection?> UpdateCollectionAsync(
        int vehicleId, int id, Action<TownCollection> change, CancellationToken ct = default)
    {
        var collection = await db.TownCollections.FirstOrDefaultAsync(c => c.Id == id && c.VehicleId == vehicleId, ct);
        if (collection is null) return null;

        change(collection);
        await db.SaveChangesAsync(ct);
        return collection;
    }

    public async Task<bool> DeleteCollectionAsync(int vehicleId, int id, CancellationToken ct = default)
    {
        var collection = await db.TownCollections.FirstOrDefaultAsync(c => c.Id == id && c.VehicleId == vehicleId, ct);
        if (collection is null) return false;

        db.TownCollections.Remove(collection);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<TripKeepsake>> ListKeepsakesAsync(int vehicleId, CancellationToken ct = default) =>
        await db.TripKeepsakes.AsNoTracking().Where(k => k.VehicleId == vehicleId).ToListAsync(ct);

    public async Task<TripKeepsake> ChangeKeepsakeAsync(
        int vehicleId, long tripId, Action<TripKeepsake> change, CancellationToken ct = default)
    {
        TripKeepsake keepsake = null!;
        await db.RetryOnceOnUniqueViolationAsync(async () =>
        {
            if (await db.TripKeepsakes.FirstOrDefaultAsync(k => k.VehicleId == vehicleId && k.TripId == tripId, ct) is { } saved) keepsake = saved;
            else db.TripKeepsakes.Add(keepsake = new TripKeepsake { VehicleId = vehicleId, TripId = tripId });
            change(keepsake);
            await db.SaveChangesAsync(ct);
        });
        return keepsake;
    }

    public Task<ChargeAwaySearch?> GetChargeAwayAsync(int vehicleId, CancellationToken ct = default) =>
        db.ChargeAwaySearches.AsNoTracking().FirstOrDefaultAsync(s => s.VehicleId == vehicleId, ct);

    public Task SaveChargeAwayAsync(ChargeAwaySearch search, CancellationToken ct = default) =>
        db.RetryOnceOnUniqueViolationAsync(async () =>
        {
            if (await db.ChargeAwaySearches.FirstOrDefaultAsync(s => s.VehicleId == search.VehicleId, ct) is { } saved)
                db.Entry(saved).CurrentValues.SetValues(search);
            else db.ChargeAwaySearches.Add(search);
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        });

    public Task<WorldPhoto?> GetPhotoAsync(int vehicleId, int id, CancellationToken ct = default) =>
        db.WorldPhotos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id && p.VehicleId == vehicleId, ct);

    public async Task<WorldPhoto> AddPhotoAsync(WorldPhoto photo, CancellationToken ct = default)
    {
        db.WorldPhotos.Add(photo);
        await db.SaveChangesAsync(ct);
        return photo;
    }

    public async Task DeletePhotoAsync(int vehicleId, int id, CancellationToken ct = default)
    {
        db.WorldPhotos.RemoveRange(await db.WorldPhotos.Where(p => p.Id == id && p.VehicleId == vehicleId).ToListAsync(ct));
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<int>> ListPhotoIdsAsync(int vehicleId, CancellationToken ct = default) =>
        await db.WorldPhotos.Where(p => p.VehicleId == vehicleId).OrderBy(p => p.Id).Select(p => p.Id).ToListAsync(ct);
}
