using GarageStack.Core.Models;

namespace GarageStack.Core.Interfaces;

/// <summary>The people who drive a vehicle, each known by their phones.</summary>
public interface IVehicleDriverRepository
{
    /// <summary>The vehicle's drivers, in the order they were added.</summary>
    Task<IReadOnlyList<VehicleDriver>> ListAsync(int vehicleId, CancellationToken ct = default);

    Task<VehicleDriver> AddAsync(VehicleDriver driver, CancellationToken ct = default);

    /// <summary>Applies <paramref name="change"/> to the driver and saves it; null when the vehicle has no such driver.</summary>
    Task<VehicleDriver?> UpdateAsync(int vehicleId, int id, Action<VehicleDriver> change, CancellationToken ct = default);

    /// <summary>Removes the driver; the trips they drove keep no driver until labelled again.</summary>
    Task<bool> DeleteAsync(int vehicleId, int id, CancellationToken ct = default);
}
