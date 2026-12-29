using GarageStack.Core.Models;

namespace GarageStack.Core.Interfaces;

/// <summary>Where the update check reads GarageStack's releases: GitHub, or the demo's samples.</summary>
public interface IReleaseSource
{
    /// <returns>
    /// The stable releases, newest first, or null when they could not be had. Never throws for an
    /// upstream failure: an update notice is never worth an error.
    /// </returns>
    Task<IReadOnlyList<Release>?> GetReleasesAsync(CancellationToken ct = default);
}
