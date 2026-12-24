using System.Globalization;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.Extensions.Localization;

namespace GarageStack.Worker.Services;

/// <summary>
/// Sends the driver's own reminders: a week ahead, on the day, and every week after it until the
/// reminder is done. Days are the server's (TZ), and nothing goes out at night.
/// </summary>
public class ReminderService(
    ILogger<ReminderService> logger,
    IServiceScopeFactory scopeFactory,
    IPushSender pushSender,
    IStringLocalizer<NotificationStrings> strings,
    TimeProvider time) : PeriodicBackgroundService(logger)
{
    /// <summary>The hour a day's reminders go out from, as the summaries do.</summary>
    internal const int FromHour = 8;

    private readonly NotificationCooldownGate _cooldownGate = new(TimeSpan.FromDays(ReminderRules.NoticeDays), time);

    protected override string Name => "Reminder check";

    protected override TimeSpan Interval => TimeSpan.FromMinutes(30);

    protected override Task RunOnceAsync(CancellationToken ct) => CheckAsync(ct);

    internal async Task CheckAsync(CancellationToken ct)
    {
        var now = TimeZoneInfo.ConvertTimeFromUtc(time.GetUtcNow().UtcDateTime, time.LocalTimeZone);
        if (now.Hour < FromHour) return;
        var today = DateOnly.FromDateTime(now);

        using var scope = scopeFactory.CreateScope();
        var due = await scope.ServiceProvider.GetRequiredService<IReminderRepository>()
            .ListAllAsync(today.AddDays(ReminderRules.NoticeDays), ct);
        if (due.Count == 0) return;

        var notifications = scope.ServiceProvider.GetRequiredService<INotificationRepository>();
        var vins = (await scope.ServiceProvider.GetRequiredService<IVehicleRepository>().GetAllAsync(ct))
            .ToDictionary(v => v.Id, v => v.Vin);

        foreach (var reminder in due)
        {
            if (!vins.TryGetValue(reminder.VehicleId, out var vin)) continue;
            if (BuildAlert(reminder, today, strings) is not { } alert) continue;
            if (!await _cooldownGate.ShouldNotifyAsync(vin, reminder.VehicleId, alert.Category, notifications, ct)) continue;

            await pushSender.SendToAllAsync(alert.Title, alert.Body, ct, alert.Category, reminder.VehicleId);
            logger.LogInformation("Reminder push sent: {Vin}/{Category}", LogRedaction.Vin(vin), alert.Category);
        }
    }

    internal readonly record struct ReminderAlert(string Category, string Title, string Body);

    /// <summary>What to send about the reminder on <paramref name="today"/>, before any cooldown; null while it is far off.</summary>
    internal static ReminderAlert? BuildAlert(Reminder reminder, DateOnly today, IStringLocalizer<NotificationStrings> strings)
    {
        var stage = ReminderRules.StageOf(reminder.DueOn, today);
        if (stage == ReminderStage.None) return null;

        // In the notification's language, as its words are: "3 maart" in Dutch.
        var date = reminder.DueOn.ToString("d MMMM yyyy", CultureInfo.CurrentUICulture);
        var days = reminder.DueOn.DayNumber - today.DayNumber;
        string when = days switch
        {
            < 0 => strings["ReminderPassedBody", date],
            0 => strings["ReminderTodayBody", date],
            1 => strings["ReminderTomorrowBody", date],
            _ => strings["ReminderAheadBody", date, days],
        };
        return new ReminderAlert(
            stage == ReminderStage.Due
                ? NotificationCategories.ReminderDue(reminder.Id, reminder.DueOn)
                : NotificationCategories.ReminderAhead(reminder.Id, reminder.DueOn),
            reminder.Name,
            string.IsNullOrWhiteSpace(reminder.Notes) ? when : $"{when}\n{reminder.Notes.Trim()}");
    }
}
