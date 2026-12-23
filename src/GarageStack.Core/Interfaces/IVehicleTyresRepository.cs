using GarageStack.Core.Models;

namespace GarageStack.Core.Interfaces;

/// <summary>The tyres on each car (<see cref="VehicleTyres"/>).</summary>
public interface IVehicleTyresRepository
{
    /// <summary>The car's tyres; a blank record, not saved, when nothing was said about them.</summary>
    Task<VehicleTyres> GetAsync(int vehicleId, CancellationToken ct = default);

    /// <summary>Applies <paramref name="change"/> to the car's tyres and saves them, adding the record when there was none.</summary>
    Task<VehicleTyres> SaveAsync(int vehicleId, Action<VehicleTyres> change, CancellationToken ct = default);
}
