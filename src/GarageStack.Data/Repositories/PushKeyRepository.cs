using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace GarageStack.Data.Repositories;

public class PushKeyRepository(AppDbContext db) : IPushKeyRepository
{
    public Task<PushKeyPair?> GetAsync(CancellationToken ct = default) =>
        db.PushKeyPairs.AsNoTracking().FirstOrDefaultAsync(k => k.Id == PushKeyPair.OnlyId, ct);

    public async Task<PushKeyPair> AddIfNoneAsync(PushKeyPair pair, CancellationToken ct = default)
    {
        if (await GetAsync(ct) is { } kept) return kept;

        db.PushKeyPairs.Add(pair);
        try
        {
            await db.SaveChangesAsync(ct);
            return pair;
        }
        catch (DbUpdateException)
        {
            // Another API started at the same moment and was first.
            db.ChangeTracker.Clear();
            if (await GetAsync(ct) is { } raced) return raced;
            throw;
        }
    }
}
