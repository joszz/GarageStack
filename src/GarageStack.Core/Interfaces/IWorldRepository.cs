using GarageStack.Core.Models;

namespace GarageStack.Core.Interfaces;

/// <summary>
/// What My world keeps: the traces read off a car's trips, the towns known so far, and what the
/// driver made of them. What it shows is worked out from these (<see cref="Helpers.WorldMap"/>).
/// </summary>
public interface IWorldRepository
{
    Task<IReadOnlyList<TripTrace>> ListTracesAsync(int vehicleId, CancellationToken ct = default);

    /// <summary>Saves traces, each in place of the one its trip had.</summary>
    Task SaveTracesAsync(int vehicleId, IReadOnlyList<TripTrace> traces, CancellationToken ct = default);

    /// <summary>Removes the traces of trips that are gone, such as the second of two that were joined.</summary>
    Task DeleteTracesAsync(int vehicleId, IReadOnlyCollection<long> tripIds, CancellationToken ct = default);

    /// <summary>Every area known, for any car, without those whose answer has ended by <paramref name="now"/>.</summary>
    Task<IReadOnlyList<TownArea>> ListAreasAsync(DateTime now, CancellationToken ct = default);

    /// <summary>Adds areas, and clears out those whose answer has ended by <paramref name="now"/>.</summary>
    Task AddAreasAsync(IReadOnlyList<TownArea> areas, DateTime now, CancellationToken ct = default);

    Task SetCoastalAsync(int areaId, bool isCoastal, CancellationToken ct = default);

    Task<IReadOnlyList<TownMark>> ListMarksAsync(int vehicleId, CancellationToken ct = default);

    /// <summary>Applies <paramref name="change"/> to the car's mark on a town, a new one if it has none, and saves it.</summary>
    Task<TownMark> ChangeMarkAsync(int vehicleId, string townKey, Action<TownMark> change, CancellationToken ct = default);

    Task<IReadOnlyList<TownCollection>> ListCollectionsAsync(int vehicleId, CancellationToken ct = default);

    Task<TownCollection> AddCollectionAsync(TownCollection collection, CancellationToken ct = default);

    /// <summary>Applies <paramref name="change"/> to a collection and saves it; null when the car has no such collection.</summary>
    Task<TownCollection?> UpdateCollectionAsync(int vehicleId, int id, Action<TownCollection> change, CancellationToken ct = default);

    Task<bool> DeleteCollectionAsync(int vehicleId, int id, CancellationToken ct = default);

    Task<IReadOnlyList<TripKeepsake>> ListKeepsakesAsync(int vehicleId, CancellationToken ct = default);

    /// <summary>Applies <paramref name="change"/> to what the driver made of a trip's stamp, starting it if need be, and saves it.</summary>
    Task<TripKeepsake> ChangeKeepsakeAsync(int vehicleId, long tripId, Action<TripKeepsake> change, CancellationToken ct = default);

    Task<ChargeAwaySearch?> GetChargeAwayAsync(int vehicleId, CancellationToken ct = default);

    /// <summary>Keeps how far the search has come, in place of what was kept before.</summary>
    Task SaveChargeAwayAsync(ChargeAwaySearch search, CancellationToken ct = default);

    Task<WorldPhoto?> GetPhotoAsync(int vehicleId, int id, CancellationToken ct = default);

    Task<WorldPhoto> AddPhotoAsync(WorldPhoto photo, CancellationToken ct = default);

    Task DeletePhotoAsync(int vehicleId, int id, CancellationToken ct = default);

    /// <summary>The ids of the car's photos, for the data export to read one at a time.</summary>
    Task<IReadOnlyList<int>> ListPhotoIdsAsync(int vehicleId, CancellationToken ct = default);
}
