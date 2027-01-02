using System.Runtime.ExceptionServices;

namespace GarageStack.Core.Helpers;

/// <summary>
/// Runs steps that have nothing to do with each other (a check per car, a clean-up per table), so
/// one that fails does not keep the rest from running.
/// </summary>
public static class Isolated
{
    /// <summary>
    /// Runs <paramref name="step"/> for every item, one after another. What failed is thrown once
    /// they have all had their turn, so the caller still logs it; one failure as it was, more than
    /// one together. Cancelling stops at once.
    /// </summary>
    public static async Task ForEachAsync<T>(IEnumerable<T> items, Func<T, Task> step, CancellationToken ct)
    {
        List<Exception>? failures = null;
        foreach (var item in items)
        {
            try
            {
                await step(item);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                (failures ??= []).Add(ex);
            }
        }

        if (failures is null) return;
        if (failures is [var only]) ExceptionDispatchInfo.Throw(only);
        throw new AggregateException(failures);
    }

    /// <summary>Runs every one of <paramref name="steps"/> on the same terms.</summary>
    public static Task RunAllAsync(CancellationToken ct, params IReadOnlyList<Func<Task>> steps) =>
        ForEachAsync(steps, step => step(), ct);
}
