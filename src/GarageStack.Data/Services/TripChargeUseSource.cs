using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;

namespace GarageStack.Data.Services;

/// <summary>What the saved trips used of the battery, read from the charge at either end of each.</summary>
public sealed class TripChargeUseSource(ITripRepository trips) : IChargeUseSource
{
    public async Task<IReadOnlyList<TripChargeUse>> ChargeUseAsync(
        int vehicleId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default) =>
        [.. (await trips.GetLogAsync(vehicleId, fromUtc, toUtc, ct))
            .Select(ChargeForTomorrow.UseOf)
            .OfType<TripChargeUse>()];
}
