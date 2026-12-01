using GarageStack.Core.Models;
using GarageStack.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace GarageStack.Api;

/// <summary>
/// Each account's session generation (<see cref="AccountSession"/>), checked on every request
/// that brings a session cookie. Cached in memory like <see cref="TokenRevocation"/>: a raise made
/// by this process updates the cache at once, and GarageStack runs as a single Api instance, so
/// nothing else can change the generation behind the cache's back.
/// </summary>
internal static class SessionGenerations
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(5);

    private static string CacheKey(string accountKey) => $"session-generation/{accountKey}";

    internal static async Task<int> CurrentAsync(AppDbContext db, IMemoryCache cache, string accountKey, CancellationToken ct)
    {
        var key = CacheKey(accountKey);
        if (cache.TryGetValue(key, out int cached))
            return cached;

        var generation = await db.AccountSessions
            .Where(a => a.AccountKey == accountKey)
            .Select(a => (int?)a.Generation)
            .FirstOrDefaultAsync(ct) ?? 0;
        cache.Set(key, generation, CacheTtl);
        return generation;
    }

    /// <summary>Raises the account's generation, so every session signed in before now stops working.</summary>
    internal static async Task<int> RaiseAsync(
        AppDbContext db, IMemoryCache cache, string accountKey, DateTime now, CancellationToken ct)
    {
        var row = await db.AccountSessions.FirstOrDefaultAsync(a => a.AccountKey == accountKey, ct);
        if (row is null)
        {
            row = new AccountSession { AccountKey = accountKey };
            db.AccountSessions.Add(row);
        }

        row.Generation++;
        row.UpdatedAt = now;
        await db.SaveChangesAsync(ct);

        cache.Set(CacheKey(accountKey), row.Generation, CacheTtl);
        return row.Generation;
    }
}
