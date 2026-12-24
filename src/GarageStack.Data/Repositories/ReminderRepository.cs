using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace GarageStack.Data.Repositories;

public class ReminderRepository(AppDbContext db) : IReminderRepository
{
    public async Task<IReadOnlyList<Reminder>> ListAsync(int vehicleId, CancellationToken ct = default) =>
        await db.Reminders.AsNoTracking()
            .Where(r => r.VehicleId == vehicleId)
            .OrderBy(r => r.DueOn).ThenBy(r => r.Id)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Reminder>> ListAllAsync(DateOnly? until = null, CancellationToken ct = default) =>
        await db.Reminders.AsNoTracking()
            .Where(r => until == null || r.DueOn <= until)
            .OrderBy(r => r.DueOn).ThenBy(r => r.Id)
            .ToListAsync(ct);

    public async Task<Reminder> AddAsync(Reminder reminder, CancellationToken ct = default)
    {
        db.Reminders.Add(reminder);
        await db.SaveChangesAsync(ct);
        return reminder;
    }

    public async Task<Reminder?> UpdateAsync(int vehicleId, int id, Action<Reminder> change, CancellationToken ct = default)
    {
        var reminder = await FindAsync(vehicleId, id, ct);
        if (reminder is null) return null;

        change(reminder);
        await db.SaveChangesAsync(ct);
        return reminder;
    }

    public async Task<bool> DeleteAsync(int vehicleId, int id, CancellationToken ct = default)
    {
        var reminder = await FindAsync(vehicleId, id, ct);
        if (reminder is null) return false;

        db.Reminders.Remove(reminder);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<ReminderDone?> CompleteAsync(int vehicleId, int id, DateOnly today, CancellationToken ct = default)
    {
        var reminder = await FindAsync(vehicleId, id, ct);
        if (reminder is null) return null;

        if (reminder.RepeatMonths is { } months)
            reminder.DueOn = ReminderRules.Next(reminder.DueOn, months, today);
        else
            db.Reminders.Remove(reminder);
        await db.SaveChangesAsync(ct);
        return new ReminderDone(reminder.RepeatMonths is null ? null : reminder);
    }

    private Task<Reminder?> FindAsync(int vehicleId, int id, CancellationToken ct) =>
        db.Reminders.FirstOrDefaultAsync(r => r.Id == id && r.VehicleId == vehicleId, ct);
}
