using GarageStack.Api;
using GarageStack.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace GarageStack.Tests;

public class SessionGenerationsTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);

    private static AppDbContext CreateDb(string? name = null) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(name ?? Guid.NewGuid().ToString())
            .Options);

    private static IMemoryCache CreateCache() => new MemoryCache(new MemoryCacheOptions());

    [Fact]
    public async Task CurrentAsync_OfAnAccountThatNeverSignedOutOthers_IsZero()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        using var cache = CreateCache();

        Assert.Equal(0, await SessionGenerations.CurrentAsync(db, cache, "account-a", ct));
    }

    [Fact]
    public async Task RaiseAsync_GoesUpByOneEachTime_ForThatAccountOnly()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        using var cache = CreateCache();

        Assert.Equal(1, await SessionGenerations.RaiseAsync(db, cache, "account-a", Now, ct));
        Assert.Equal(2, await SessionGenerations.RaiseAsync(db, cache, "account-a", Now, ct));

        Assert.Equal(2, await SessionGenerations.CurrentAsync(db, cache, "account-a", ct));
        Assert.Equal(0, await SessionGenerations.CurrentAsync(db, cache, "account-b", ct));
    }

    [Fact]
    public async Task RaiseAsync_UpdatesAnAnswerAlreadyCached()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateDb();
        using var cache = CreateCache();
        Assert.Equal(0, await SessionGenerations.CurrentAsync(db, cache, "account-a", ct));

        await SessionGenerations.RaiseAsync(db, cache, "account-a", Now, ct);

        Assert.Equal(1, await SessionGenerations.CurrentAsync(db, cache, "account-a", ct));
    }

    [Fact]
    public async Task CurrentAsync_SecondCheck_IsAnsweredFromCacheWithoutTheDatabase()
    {
        var ct = TestContext.Current.CancellationToken;
        var name = Guid.NewGuid().ToString();
        using var cache = CreateCache();
        await using (var db = CreateDb(name))
            Assert.Equal(0, await SessionGenerations.CurrentAsync(db, cache, "account-a", ct));

        // Raised behind the cache's back, as only another process could: the cached answer stands.
        await using (var other = CreateDb(name))
            await SessionGenerations.RaiseAsync(other, CreateCache(), "account-a", Now, ct);

        await using var again = CreateDb(name);
        Assert.Equal(0, await SessionGenerations.CurrentAsync(again, cache, "account-a", ct));
    }
}
