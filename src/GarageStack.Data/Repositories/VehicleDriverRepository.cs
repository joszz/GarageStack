using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace GarageStack.Data.Repositories;

public class VehicleDriverRepository(AppDbContext db) : IVehicleDriverRepository
{
    public async Task<IReadOnlyList<VehicleDriver>> ListAsync(int vehicleId, CancellationToken ct = default) =>
        await db.VehicleDrivers.AsNoTracking()
            .Where(d => d.VehicleId == vehicleId)
            .OrderBy(d => d.Id)
            .ToListAsync(ct);

    public async Task<VehicleDriver> AddAsync(VehicleDriver driver, CancellationToken ct = default)
    {
        db.VehicleDrivers.Add(driver);
        await db.SaveChangesAsync(ct);
        return driver;
    }

    public async Task<VehicleDriver?> UpdateAsync(int vehicleId, int id, Action<VehicleDriver> change, CancellationToken ct = default)
    {
        var driver = await db.VehicleDrivers.FirstOrDefaultAsync(d => d.Id == id && d.VehicleId == vehicleId, ct);
        if (driver is null) return null;

        change(driver);
        await db.SaveChangesAsync(ct);
        return driver;
    }

    public async Task<bool> DeleteAsync(int vehicleId, int id, CancellationToken ct = default)
    {
        var driver = await db.VehicleDrivers.FirstOrDefaultAsync(d => d.Id == id && d.VehicleId == vehicleId, ct);
        if (driver is null) return false;

        db.VehicleDrivers.Remove(driver);
        await db.SaveChangesAsync(ct);
        return true;
    }
}
