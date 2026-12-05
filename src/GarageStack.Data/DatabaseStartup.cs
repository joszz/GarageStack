using GarageStack.Data.Repositories;
using Microsoft.Extensions.Logging;

namespace GarageStack.Data;

/// <summary>
/// Runs the API's first database step (the migrations) once PostgreSQL takes connections. A host
/// that boots the database and GarageStack together, or restarts PostgreSQL, has it answer "the
/// database system is starting up" (57P03) or refuse the connection for a few seconds; the API
/// used to stop there with a Fatal line, and came back only where Docker restarts it (an install
/// in #570 logged that). It now waits, up to <see cref="MaxWait"/>, and gives up only then.
/// </summary>
public static class DatabaseStartup
{
    /// <summary>How long the database is waited for before the API gives up.</summary>
    public static readonly TimeSpan MaxWait = TimeSpan.FromMinutes(2);

    /// <summary>How long between two tries.</summary>
    public static readonly TimeSpan RetryEvery = TimeSpan.FromSeconds(3);

    public static Task RunWhenReadyAsync(
        Func<CancellationToken, Task> step, ILogger logger, TimeProvider clock, CancellationToken ct = default) =>
        RunWhenReadyAsync(step, logger, (delay, token) => Task.Delay(delay, clock, token), ct);

    internal static async Task RunWhenReadyAsync(
        Func<CancellationToken, Task> step, ILogger logger, Func<TimeSpan, CancellationToken, Task> wait, CancellationToken ct)
    {
        var tries = (int)(MaxWait / RetryEvery);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await step(ct);
                if (attempt > 1)
                    logger.LogInformation("The database is ready, after {Attempts} tries", attempt);
                return;
            }
            catch (Exception ex) when (attempt < tries && !ct.IsCancellationRequested && PostgresErrors.IsNotReadyYet(ex))
            {
                // Once, not per try: the line says all there is until it works or gives up.
                if (attempt == 1)
                    logger.LogWarning(
                        "The database is not ready yet ({Reason}); trying again every {Every} for up to {MaxWait}",
                        ex.GetBaseException().Message, RetryEvery, MaxWait);
                await wait(RetryEvery, ct);
            }
        }
    }
}
