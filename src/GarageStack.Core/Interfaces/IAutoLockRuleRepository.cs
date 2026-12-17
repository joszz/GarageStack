using GarageStack.Core.Models;

namespace GarageStack.Core.Interfaces;

/// <summary>
/// Walk-away locking rules, written by both processes: the Api saves what the user sets, the
/// Worker claims a lock and records how it went. Every write goes through here, so the two cannot
/// overwrite each other unseen (see <see cref="AutoLockRule.Version"/>).
/// </summary>
public interface IAutoLockRuleRepository
{
    /// <summary>The car's rule, or null when it was never set up.</summary>
    Task<AutoLockRule?> GetAsync(int vehicleId, CancellationToken ct = default);

    /// <summary>
    /// Applies <paramref name="change"/> to the car's rule, made first when it has none, and saves
    /// it. When the other process saved the rule first, applies it again to what that save left.
    /// </summary>
    Task<AutoLockRule> SaveAsync(int vehicleId, Action<AutoLockRule> change, CancellationToken ct = default);

    /// <summary>The cars whose rule is switched on, each with its rule.</summary>
    Task<IReadOnlyList<Vehicle>> GetEnabledAsync(CancellationToken ct = default);

    /// <summary>
    /// Applies <paramref name="claim"/> to <paramref name="read"/> (the rule as it was read) and
    /// saves, unless the rule was saved since. False then, and nothing is sent: the next pass reads
    /// the rule as it is now.
    /// </summary>
    Task<bool> TryClaimAsync(AutoLockRule read, Action<AutoLockRule> claim, CancellationToken ct = default);
}
