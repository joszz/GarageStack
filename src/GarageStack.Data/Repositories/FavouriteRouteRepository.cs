using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace GarageStack.Data.Repositories;

public class FavouriteRouteRepository(AppDbContext db) : IFavouriteRouteRepository
{
    public async Task<IReadOnlyList<FavouriteRoute>> ListAsync(int vehicleId, CancellationToken ct = default) =>
        await db.FavouriteRoutes.AsNoTracking()
            .Where(r => r.VehicleId == vehicleId)
            .OrderBy(r => r.Id)
            .ToListAsync(ct);

    public Task<FavouriteRoute?> GetAsync(int vehicleId, int id, CancellationToken ct = default) =>
        db.FavouriteRoutes.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id && r.VehicleId == vehicleId, ct);

    public async Task<FavouriteRoute> AddAsync(FavouriteRoute route, CancellationToken ct = default)
    {
        db.FavouriteRoutes.Add(route);
        await db.SaveChangesAsync(ct);
        return route;
    }

    public async Task<FavouriteRoute?> UpdateAsync(int vehicleId, int id, Action<FavouriteRoute> change, CancellationToken ct = default)
    {
        var route = await db.FavouriteRoutes.FirstOrDefaultAsync(r => r.Id == id && r.VehicleId == vehicleId, ct);
        if (route is null) return null;

        change(route);
        await db.SaveChangesAsync(ct);
        return route;
    }

    public async Task<bool> DeleteAsync(int vehicleId, int id, CancellationToken ct = default)
    {
        var route = await db.FavouriteRoutes.FirstOrDefaultAsync(r => r.Id == id && r.VehicleId == vehicleId, ct);
        if (route is null) return false;

        db.FavouriteRoutes.Remove(route);
        await db.SaveChangesAsync(ct);
        return true;
    }
}
