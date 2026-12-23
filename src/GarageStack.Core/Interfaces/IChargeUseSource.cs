namespace GarageStack.Core.Interfaces;

/// <summary>How much charge the car's trips used: what the usual use of a day's drives is learned from.</summary>
public interface IChargeUseSource
{
    /// <summary>
    /// Every trip of the car between <paramref name="fromUtc"/> and <paramref name="toUtc"/> whose
    /// charge was read at both ends, hidden trips left out.
    /// </summary>
    Task<IReadOnlyList<TripChargeUse>> ChargeUseAsync(
        int vehicleId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
}

/// <summary>
/// A trip's start (UTC) and the battery percentage points it used: what the charge fell by while
/// driving, never below nothing, so a charge stop between trips does not count against it.
/// </summary>
public sealed record TripChargeUse(DateTime StartedAtUtc, double UsedPercent);
