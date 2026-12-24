using GarageStack.Core.Models;

namespace GarageStack.Core.Interfaces;

/// <summary>The driver's own reminders, per car.</summary>
public interface IReminderRepository
{
    /// <summary>A vehicle's reminders, the soonest first.</summary>
    Task<IReadOnlyList<Reminder>> ListAsync(int vehicleId, CancellationToken ct = default);

    /// <summary>Every vehicle's reminders for <paramref name="until"/> or earlier, or all of them without it.</summary>
    Task<IReadOnlyList<Reminder>> ListAllAsync(DateOnly? until = null, CancellationToken ct = default);

    Task<Reminder> AddAsync(Reminder reminder, CancellationToken ct = default);

    /// <summary>Applies <paramref name="change"/> to the reminder and saves it. Null when the vehicle has no such reminder.</summary>
    Task<Reminder?> UpdateAsync(int vehicleId, int id, Action<Reminder> change, CancellationToken ct = default);

    /// <returns>false when the vehicle has no such reminder.</returns>
    Task<bool> DeleteAsync(int vehicleId, int id, CancellationToken ct = default);

    /// <summary>
    /// Ticks the reminder off: a repeating one moves on to its next day after <paramref name="today"/>,
    /// any other is deleted. Null when the vehicle has no such reminder.
    /// </summary>
    Task<ReminderDone?> CompleteAsync(int vehicleId, int id, DateOnly today, CancellationToken ct = default);
}

/// <summary>A reminder just done.</summary>
/// <param name="Next">The reminder as it comes back, or null when it does not and is gone.</param>
public sealed record ReminderDone(Reminder? Next);
