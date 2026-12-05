using GarageStack.Core.Models;

namespace GarageStack.Core.Interfaces;

/// <summary>A vehicle's favourite routes, the drives whose runs it compares.</summary>
public interface IFavouriteRouteRepository
{
    /// <summary>The vehicle's routes, in the order they were added.</summary>
    Task<IReadOnlyList<FavouriteRoute>> ListAsync(int vehicleId, CancellationToken ct = default);

    Task<FavouriteRoute?> GetAsync(int vehicleId, int id, CancellationToken ct = default);

    Task<FavouriteRoute> AddAsync(FavouriteRoute route, CancellationToken ct = default);

    /// <summary>Applies <paramref name="change"/> to the route and saves it; null when the vehicle has no such route.</summary>
    Task<FavouriteRoute?> UpdateAsync(int vehicleId, int id, Action<FavouriteRoute> change, CancellationToken ct = default);

    Task<bool> DeleteAsync(int vehicleId, int id, CancellationToken ct = default);
}
