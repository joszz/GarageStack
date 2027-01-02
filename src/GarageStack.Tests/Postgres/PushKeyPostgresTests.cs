using GarageStack.Core.Models;
using GarageStack.Data.Repositories;
using Microsoft.EntityFrameworkCore;

namespace GarageStack.Tests;

// That there is only ever one pair rests on the primary key, which needs the real database.
public class PushKeyPostgresTests
{
    [Fact]
    public async Task TwoApisStartingTogether_EndUpWithTheSamePair()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgresDatabase.CreateAsync(ct);

        var kept = await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
        {
            await using var db = database.CreateContext();
            return (await new PushKeyRepository(db).AddIfNoneAsync(PushKeyPair.Create(DateTime.UtcNow), ct)).PublicKey;
        }));

        await using var check = database.CreateContext();
        var stored = Assert.Single(await check.PushKeyPairs.AsNoTracking().ToListAsync(ct));
        Assert.All(kept, key => Assert.Equal(stored.PublicKey, key));
    }
}
