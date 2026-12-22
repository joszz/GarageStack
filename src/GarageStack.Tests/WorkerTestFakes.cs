using System.Net.Sockets;
using GarageStack.Core.Interfaces;
using GarageStack.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Npgsql;

namespace GarageStack.Tests;

// Shared by the Worker tests, whose services and MQTT handlers need an IServiceScopeFactory
// and an IPushSender.

internal sealed class FakePushSender : IPushSender
{
    public List<(string Title, string Body, string? Category)> Sent { get; } = [];

    /// <summary>The time to live each message asked for, in the order sent.</summary>
    public List<TimeSpan?> TimesToLive { get; } = [];

    public Task SendToAllAsync(
        string title, string body, CancellationToken ct = default, string? category = null, int? vehicleId = null,
        TimeSpan? timeToLive = null)
    {
        Sent.Add((title, body, category));
        TimesToLive.Add(timeToLive);
        return Task.CompletedTask;
    }
}

// PostgreSQL refusing connections for the first few scopes (a restart, an update of its
// container), then the real services behind it.
internal sealed class DatabaseDownScopeFactory(IServiceScopeFactory inner, int failures, Action? onRefused = null) : IServiceScopeFactory
{
    private int _refused;
    public int Refused => Volatile.Read(ref _refused);

    public IServiceScope CreateScope()
    {
        if (Interlocked.Increment(ref _refused) <= failures)
        {
            onRefused?.Invoke();
            throw new NpgsqlException("Failed to connect", new SocketException((int)SocketError.ConnectionRefused));
        }

        Interlocked.Decrement(ref _refused);
        return inner.CreateScope();
    }
}

// A clock that stands still until a test moves it on.
internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;

    public override DateTimeOffset GetUtcNow() => _now;

    /// <summary>The time zone the clock is in; the machine's own when not set.</summary>
    public TimeZoneInfo? Zone { get; init; }

    public override TimeZoneInfo LocalTimeZone => Zone ?? base.LocalTimeZone;

    public void Advance(TimeSpan by) => _now += by;
}

internal sealed class FakeServiceScopeFactory : IServiceScopeFactory
{
    // Every database step starts with a scope, so a count of zero means nothing was attempted.
    private int _createdScopes;
    public int CreatedScopes => Volatile.Read(ref _createdScopes);

    public IServiceScope CreateScope()
    {
        Interlocked.Increment(ref _createdScopes);
        return new FakeScope();
    }

    private sealed class FakeScope : IServiceScope
    {
        public IServiceProvider ServiceProvider { get; } = new FakeServiceProvider();
        public void Dispose() { }
    }

    private sealed class FakeServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }
}

// The real resource-backed localizer, exactly as the Worker host builds it, so the tests also
// prove the resx files are found (a marker type in the wrong namespace fails silently with
// keys instead of texts).
internal static class WorkerLocalizer
{
    public static IStringLocalizer<NotificationStrings> Notifications() =>
        new ServiceCollection()
            .AddLogging()
            .AddLocalization(o => o.ResourcesPath = "Resources")
            .BuildServiceProvider()
            .GetRequiredService<IStringLocalizer<NotificationStrings>>();
}
