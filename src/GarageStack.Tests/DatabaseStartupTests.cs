using System.Net.Sockets;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace GarageStack.Tests;

// #570: the database restarted with the host, and the API stopped at its first query.
public class DatabaseStartupTests
{
    private static PostgresException StartingUp() =>
        new("the database system is starting up", "FATAL", "FATAL", PostgresErrorCodes.CannotConnectNow);

    [Fact]
    public async Task WaitsWhileTheDatabaseStartsUp_ThenRunsTheStep()
    {
        var ct = TestContext.Current.CancellationToken;
        var tries = 0;
        var waits = new List<TimeSpan>();

        await DatabaseStartup.RunWhenReadyAsync(
            _ => ++tries < 3 ? throw StartingUp() : Task.CompletedTask,
            NullLogger.Instance,
            (delay, _) => { waits.Add(delay); return Task.CompletedTask; },
            ct);

        Assert.Equal(3, tries);
        Assert.Equal([DatabaseStartup.RetryEvery, DatabaseStartup.RetryEvery], waits);
    }

    [Fact]
    public async Task ARealError_IsNotWaitedOut()
    {
        var ct = TestContext.Current.CancellationToken;
        var tries = 0;

        await Assert.ThrowsAsync<PostgresException>(() => DatabaseStartup.RunWhenReadyAsync(
            _ =>
            {
                tries++;
                throw new PostgresException("password authentication failed", "FATAL", "FATAL", PostgresErrorCodes.InvalidPassword);
            },
            NullLogger.Instance,
            (_, _) => Task.CompletedTask,
            ct));
        Assert.Equal(1, tries);
    }

    [Fact]
    public async Task GivesUpAfterTheLongestWait()
    {
        var ct = TestContext.Current.CancellationToken;
        var tries = 0;

        await Assert.ThrowsAsync<PostgresException>(() => DatabaseStartup.RunWhenReadyAsync(
            _ => { tries++; throw StartingUp(); },
            NullLogger.Instance,
            (_, _) => Task.CompletedTask,
            ct));
        Assert.Equal((int)(DatabaseStartup.MaxWait / DatabaseStartup.RetryEvery), tries);
    }

    [Fact]
    public void NotReadyYet_CoversStartingUp_AndAConnectionRefused_ThroughWrappers()
    {
        var refused = new NpgsqlException("Failed to connect", new SocketException((int)SocketError.ConnectionRefused));

        Assert.True(PostgresErrors.IsNotReadyYet(StartingUp()));
        Assert.True(PostgresErrors.IsNotReadyYet(refused));
        Assert.True(PostgresErrors.IsNotReadyYet(new InvalidOperationException("transient", StartingUp())));
        Assert.False(PostgresErrors.IsNotReadyYet(new InvalidOperationException("No such table")));
    }
}
