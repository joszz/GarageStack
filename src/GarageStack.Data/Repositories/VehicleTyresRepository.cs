using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace GarageStack.Data.Repositories;

public sealed class VehicleTyresRepository(AppDbContext db) : IVehicleTyresRepository
{
    public async Task<VehicleTyres> GetAsync(int vehicleId, CancellationToken ct = default) =>
        await db.VehicleTyres.AsNoTracking().FirstOrDefaultAsync(t => t.VehicleId == vehicleId, ct)
        ?? new VehicleTyres { VehicleId = vehicleId };

    public async Task<VehicleTyres> SaveAsync(int vehicleId, Action<VehicleTyres> change, CancellationToken ct = default)
    {
        var tyres = await db.VehicleTyres.FirstOrDefaultAsync(t => t.VehicleId == vehicleId, ct);
        if (tyres is null)
        {
            tyres = new VehicleTyres { VehicleId = vehicleId };
            db.VehicleTyres.Add(tyres);
        }
        change(tyres);
        await db.SaveChangesAsync(ct);
        return tyres;
    }
}
