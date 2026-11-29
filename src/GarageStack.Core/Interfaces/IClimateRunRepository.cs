using GarageStack.Core.Models;

namespace GarageStack.Core.Interfaces;

/// <summary>
/// Climate runs, written by both processes: the Api starts, extends and stops them, the Worker
/// restarts and ends them. Every write goes through here, so the two cannot overwrite each other
/// unseen (see <see cref="ClimateRun.Version"/>).
/// </summary>
public interface IClimateRunRepository
{
    /// <summary>The car's run, going on or the last one that ended; null when it never had one.</summary>
    Task<ClimateRun?> GetAsync(int vehicleId, CancellationToken ct = default);

    /// <summary>Starts <paramref name="run"/>, in place of whatever run the car had.</summary>
    Task<ClimateRun> StartAsync(ClimateRun run, CancellationToken ct = default);

    /// <summary>
    /// Applies <paramref name="change"/> to the car's run and saves it; null when the car has no
    /// run, or none with <paramref name="runId"/> when that is given. When the other process saved
    /// the run first, applies it again to what that save left; <paramref name="change"/> returns
    /// false to leave the run as it is.
    /// </summary>
    Task<ClimateRun?> UpdateAsync(int vehicleId, Func<ClimateRun, bool> change, int? runId = null, CancellationToken ct = default);

    /// <summary>The runs going on, with their vehicle.</summary>
    Task<IReadOnlyList<ClimateRun>> ListActiveAsync(CancellationToken ct = default);
}
