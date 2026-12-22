using GarageStack.Core.Models;

namespace GarageStack.Core.Interfaces;

/// <summary>
/// A vehicle's saved places: home and work, which label trips between them as commutes, and other
/// places with a purpose of their own.
/// </summary>
public interface ICommutePlaceRepository
{
    /// <summary>The vehicle's places: home, then work places, then other places, each in the order they were added.</summary>
    Task<IReadOnlyList<CommutePlace>> ListAsync(int vehicleId, CancellationToken ct = default);

    Task<CommutePlace> AddAsync(CommutePlace place, CancellationToken ct = default);

    /// <summary>Applies <paramref name="change"/> to the place and saves it; null when the vehicle has no such place.</summary>
    Task<CommutePlace?> UpdateAsync(int vehicleId, int id, Action<CommutePlace> change, CancellationToken ct = default);

    /// <summary>Removes the place; the climate schedules that started before leaving it are switched off and keep a set time.</summary>
    Task<bool> DeleteAsync(int vehicleId, int id, CancellationToken ct = default);
}
