using GarageStack.Core.Helpers;

namespace GarageStack.Tests;

public class IsolatedTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EveryItemGetsItsTurn_AndTheFailureIsThrownAsItWas()
    {
        List<int> done = [];
        var failure = new InvalidOperationException("car 2");

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => Isolated.ForEachAsync([1, 2, 3], item =>
        {
            if (item == 2) throw failure;
            done.Add(item);
            return Task.CompletedTask;
        }, Ct));

        Assert.Same(failure, thrown);
        Assert.Equal([1, 3], done);
    }

    [Fact]
    public async Task SeveralFailures_AreThrownTogether()
    {
        var thrown = await Assert.ThrowsAsync<AggregateException>(() => Isolated.RunAllAsync(Ct,
            () => throw new InvalidOperationException("first"),
            () => Task.CompletedTask,
            () => throw new InvalidOperationException("third")));

        Assert.Equal(["first", "third"], thrown.InnerExceptions.Select(e => e.Message));
    }

    [Fact]
    public async Task Cancelling_StopsAtOnce()
    {
        using var stop = new CancellationTokenSource();
        List<int> begun = [];

        await Assert.ThrowsAsync<OperationCanceledException>(() => Isolated.ForEachAsync([1, 2], item =>
        {
            begun.Add(item);
            stop.Cancel();
            stop.Token.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }, stop.Token));

        Assert.Equal([1], begun);
    }
}
