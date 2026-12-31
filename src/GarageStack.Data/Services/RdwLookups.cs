using GarageStack.Core.Configuration;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Data.Services;

/// <summary>
/// The one rule for whether a stored RDW lookup may be used: lookups are switched on, and it is
/// about the plate the car has now. A lookup for another plate is about another car, and one can
/// be left behind when a plate is changed or cleared while it runs. Whoever shows, counts or
/// announces what the RDW said reads it through here.
/// </summary>
public sealed class RdwLookups(IRdwRepository repository, RdwOptions options)
{
    /// <summary>
    /// The lookup for the car's plate, also when the RDW knew no vehicle by it
    /// (<see cref="RdwVehicleInfo.Found"/> false), which the RDW card says. Null when there is none.
    /// </summary>
    public async Task<RdwVehicleInfo?> GetForPlateAsync(Vehicle vehicle, CancellationToken ct = default)
    {
        if (!options.Enabled || vehicle.LicensePlate is null) return null;
        var info = await repository.GetAsync(vehicle.Id, ct);
        return IsForPlate(info, vehicle.LicensePlate) ? info : null;
    }

    /// <summary>What the RDW knows about the car, or null when there is nothing to go by.</summary>
    public async Task<RdwVehicleInfo?> GetCurrentAsync(Vehicle vehicle, CancellationToken ct = default) =>
        await GetForPlateAsync(vehicle, ct) is { Found: true } info ? info : null;

    /// <summary>Whether <paramref name="info"/> is about <paramref name="licensePlate"/>, the plate a car has now.</summary>
    public static bool IsForPlate(RdwVehicleInfo? info, string? licensePlate) =>
        info is not null && licensePlate is not null && info.LicensePlate == licensePlate;
}
