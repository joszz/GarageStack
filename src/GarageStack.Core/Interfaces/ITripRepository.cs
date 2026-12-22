using GarageStack.Core.Models;

namespace GarageStack.Core.Interfaces;

/// <summary>
/// A vehicle's trips: the finished ones the Worker has saved, and the newer fixes it has not cut
/// into saved trips yet. <see cref="Vehicle.TripsRecordedUntil"/> is the line between the two.
/// </summary>
public interface ITripRepository
{
    /// <summary>
    /// Trips starting between <paramref name="from"/> and <paramref name="to"/>, oldest first: the
    /// saved ones, followed by the trips cut live from the fixes past the recording line, which
    /// includes the trip being driven.
    /// </summary>
    Task<IReadOnlyList<TripDto>> GetTripsAsync(int vehicleId, DateTime from, DateTime to, CancellationToken ct = default);

    /// <summary>
    /// The same trips as <see cref="GetTripsAsync"/>, without their fixes. Saved trips are read
    /// from their stored figures, so a long period costs a row per trip rather than its GPS history.
    /// </summary>
    Task<IReadOnlyList<TripSummaryDto>> GetSummariesAsync(int vehicleId, DateTime from, DateTime to, CancellationToken ct = default);

    /// <summary>
    /// Works out the speed figures of up to <paramref name="batchSize"/> saved trips that have none
    /// yet, trips saved before they were stored. Returns how many it did; fewer than the batch means
    /// none are left.
    /// </summary>
    Task<int> FillSpeedFiguresAsync(int batchSize, CancellationToken ct = default);

    /// <summary>
    /// Works out what the day counter rose by over up to <paramref name="batchSize"/> saved trips
    /// that have not been looked at yet, trips saved before <see cref="Trip.CounterUsed"/> was
    /// stored. Returns how many it did; fewer than the batch means none are left.
    /// </summary>
    Task<int> FillCounterUseAsync(int batchSize, CancellationToken ct = default);

    /// <summary>
    /// The vehicle's newest trip at <paramref name="now"/>: the one being driven or finished but not
    /// saved yet when there is one, otherwise the newest saved trip. Null when it has none.
    /// </summary>
    Task<TripDto?> GetLatestAsync(int vehicleId, DateTime now, CancellationToken ct = default);

    /// <summary>The vehicle's <see cref="Vehicle.TripsRecordedUntil"/>, or null when nothing has been recorded.</summary>
    Task<DateTime?> GetRecordedUntilAsync(int vehicleId, CancellationToken ct = default);

    /// <summary>
    /// Saves <paramref name="trips"/> and moves the recording line to <paramref name="recordedUntil"/>
    /// in one transaction, so a trip is never saved without the line passing it, or the other way round.
    /// </summary>
    Task SaveRecordedAsync(int vehicleId, IReadOnlyList<RecordedTrip> trips, DateTime recordedUntil, CancellationToken ct = default);

    /// <summary>
    /// The trip log: saved trips starting from <paramref name="from"/> up to (not including)
    /// <paramref name="to"/>, oldest first. Only saved trips, since only they can be annotated.
    /// </summary>
    Task<IReadOnlyList<TripLogEntry>> GetLogAsync(int vehicleId, DateTime from, DateTime to, CancellationToken ct = default);

    /// <summary>The log entries for <paramref name="ids"/> that belong to the vehicle, in no particular order.</summary>
    Task<IReadOnlyList<TripLogEntry>> GetLogEntriesAsync(int vehicleId, IReadOnlyCollection<long> ids, CancellationToken ct = default);

    /// <summary>
    /// Records what a trip was for and any notes, replacing what was there. A purpose that changes
    /// counts as chosen by hand, and is no longer labelled automatically. Returns the updated
    /// entry, or null when the vehicle has no such trip.
    /// </summary>
    Task<TripLogEntry?> SetPurposeAndNotesAsync(int vehicleId, long id, TripPurpose? purpose, string? notes, CancellationToken ct = default);

    /// <summary>
    /// Sets the purpose of every trip in <paramref name="ids"/> that belongs to the vehicle, by
    /// hand, leaving its notes alone. Returns how many trips were changed.
    /// </summary>
    Task<int> SetPurposeAsync(int vehicleId, IReadOnlyCollection<long> ids, TripPurpose? purpose, CancellationToken ct = default);

    /// <summary>
    /// Labels every trip nobody chose a purpose for against <paramref name="places"/>: the
    /// purpose <see cref="Helpers.CommuteRule.AutomaticPurpose"/> gives it, or none. Trips someone chose for are left
    /// alone, so moving home or work re-labels only what was labelled automatically.
    /// </summary>
    Task<CommuteRelabel> RelabelCommutesAsync(int vehicleId, IReadOnlyList<CommutePlace> places, CancellationToken ct = default);

    /// <summary>
    /// Labels every trip a phone travelled in, or that has a driver, against <paramref name="drivers"/>
    /// (<see cref="Helpers.TripDrivers.Relabel(TripDriverLabel, IReadOnlyList{VehicleDriver})"/>): which drivers were on board, and
    /// who drove where nobody chose. Returns how many trips changed.
    /// </summary>
    Task<int> RelabelDriversAsync(int vehicleId, IReadOnlyList<VehicleDriver> drivers, CancellationToken ct = default);

    /// <summary>
    /// Records who drove a saved trip; null hands it back to the phones on board. Returns the
    /// updated entry, or null when the vehicle has no such trip. The caller checks the driver is the vehicle's.
    /// </summary>
    Task<TripLogEntry?> SetDriverAsync(int vehicleId, long id, int? driverId, CancellationToken ct = default);

    /// <summary>
    /// Hides a saved trip from the map, the statistics, the dashboard and the trip log's totals,
    /// or shows it again. Returns the updated entry, or null when the vehicle has no such trip.
    /// </summary>
    Task<TripLogEntry?> SetHiddenAsync(int vehicleId, long id, bool hidden, CancellationToken ct = default);

    /// <summary>
    /// Stars a saved trip, or takes the star off again. Returns the updated entry, or null when
    /// the vehicle has no such trip.
    /// </summary>
    Task<TripLogEntry?> SetFavouriteAsync(int vehicleId, long id, bool favourite, CancellationToken ct = default);

    /// <summary>
    /// Every saved trip that is a run of <paramref name="route"/> (<see cref="Helpers.FavouriteRouteRule"/>),
    /// oldest first, as the trip log shows it. Hidden trips are left out, as they are of everything
    /// that counts.
    /// </summary>
    Task<IReadOnlyList<TripLogEntry>> GetRouteRunsAsync(int vehicleId, FavouriteRoute route, CancellationToken ct = default);

    /// <summary>
    /// Joins a saved trip with the saved trip after it, into one from the first one's start to the
    /// second one's end: two trips a short stop (a fuel station, a drop-off) split. The joined trip
    /// keeps the first one's id; the second is removed. A purpose someone chose is kept, the first
    /// trip's before the second's; otherwise it is labelled again from its new ends, so home to a
    /// fuel station to work becomes a commute.
    /// </summary>
    Task<TripMergeResult> MergeWithNextAsync(int vehicleId, long id, CancellationToken ct = default);

    /// <summary>
    /// Undoes the last join that made this trip: puts back the two trips exactly as they were just
    /// before it, the second with its own id again. What changed on the joined trip since is lost.
    /// A purpose nobody chose is labelled again from home and work as they are now.
    /// </summary>
    Task<TripUnjoinResult> UnjoinAsync(int vehicleId, long id, CancellationToken ct = default);

    /// <summary>
    /// The routes of a car's trips starting between <paramref name="from"/> and <paramref name="to"/>,
    /// oldest first, read in one pass for the data export. A trip whose points cannot be read is
    /// left out, as everywhere else; an unreadable recorded route only drops its original points.
    /// </summary>
    IAsyncEnumerable<TripRoute> GetRoutesAsync(int vehicleId, DateTime from, DateTime to, CancellationToken ct = default);

    /// <summary>
    /// What the trip editor needs for a saved trip: its points, the points as recorded when it was
    /// edited, where the car stood before and after it, and the times its points must stay within.
    /// </summary>
    Task<TripEditResult> GetEditorAsync(int vehicleId, long id, CancellationToken ct = default);

    /// <summary>
    /// Replaces a saved trip's route with <paramref name="points"/>, once <see cref="Helpers.TripEdit.TryBuild"/>
    /// accepts them. The points as recorded are kept on the first edit. The distance, the ends and
    /// the speed figures follow the new points; an end that moved has its address looked up again,
    /// and a purpose nobody chose is labelled again. The odometer readings stay as they are.
    /// </summary>
    Task<TripEditResult> SetPointsAsync(int vehicleId, long id, IReadOnlyList<TripPointInput>? points, CancellationToken ct = default);

    /// <summary>Puts a saved trip's route back as it was recorded, undoing every edit.</summary>
    Task<TripEditResult> ResetPointsAsync(int vehicleId, long id, CancellationToken ct = default);

    /// <summary>
    /// Keeps the places now known for these trips. A null place leaves what is stored alone, so a
    /// caller can pass only what it has just resolved.
    /// </summary>
    Task SavePlacesAsync(int vehicleId, IReadOnlyList<TripPlaces> places, CancellationToken ct = default);
}
