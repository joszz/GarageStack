using GarageStack.Core.Models;

namespace GarageStack.Core.Interfaces;

/// <summary>The live trip links of each car.</summary>
public interface ILiveTripLinkRepository
{
    /// <summary>The car's links that have not expired or been stopped at <paramref name="now"/>, newest first.</summary>
    Task<IReadOnlyList<LiveTripLink>> ListOpenAsync(int vehicleId, DateTime now, CancellationToken ct = default);

    /// <summary>The link with this token hash, whatever its state; null when there is none.</summary>
    Task<LiveTripLink?> FindByHashAsync(string tokenHash, CancellationToken ct = default);

    /// <summary>Saves a new link, and drops the car's links that expired before <paramref name="forgetBefore"/>.</summary>
    Task<LiveTripLink> AddAsync(LiveTripLink link, DateTime forgetBefore, CancellationToken ct = default);

    /// <summary>Stops one of the car's links at <paramref name="now"/>. False when the car has no such link.</summary>
    Task<bool> StopAsync(int vehicleId, int id, DateTime now, CancellationToken ct = default);
}
