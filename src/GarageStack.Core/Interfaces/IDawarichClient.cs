using GarageStack.Core.Models;

namespace GarageStack.Core.Interfaces;

public enum DawarichHealth { Ok, BadKey, Unreachable }

public interface IDawarichClient
{
    Task<IReadOnlyList<PhoneFix>> GetPointsAsync(DateTime from, DateTime to, CancellationToken ct);
    Task<IReadOnlyList<PhoneTracker>> GetTrackersAsync(DateTime since, CancellationToken ct);
    Task<DawarichHealth> CheckAsync(CancellationToken ct);
}

// Only safe messages cross the HTTP boundary. Inner exceptions can contain URLs or response data.
public sealed class DawarichException(
    string message, bool badKey = false, bool retryable = true, string reason = DawarichException.Unreachable) : Exception(message)
{
    /// <summary>No connection to Dawarich: a wrong address, or a network the container is not on.</summary>
    public const string Unreachable = "unreachable";
    /// <summary>Dawarich took the request and did not answer in time.</summary>
    public const string Timeout = "timeout";
    /// <summary>Dawarich, or a proxy in front of it, answered with an error.</summary>
    public const string ServerError = "serverError";
    /// <summary>Dawarich refused the API key.</summary>
    public const string RefusedKey = "badKey";

    public bool BadKey { get; } = badKey;
    public bool Retryable { get; } = retryable;
    /// <summary>What went wrong, as one of the codes above.</summary>
    public string Reason { get; } = badKey ? RefusedKey : reason;
}
