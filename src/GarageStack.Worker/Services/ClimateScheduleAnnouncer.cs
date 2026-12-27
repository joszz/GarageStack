using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.Extensions.Localization;

namespace GarageStack.Worker.Services;

/// <summary>
/// Tells the user a climate schedule is about to run, once per run, with a button to skip it. Says
/// nothing while the run would not go ahead anyway, and looks again on the next pass: a car still
/// being driven may be parked by then.
/// </summary>
public sealed class ClimateScheduleAnnouncer(
    ClimateScheduleConditionReader conditions,
    IPushSender pushSender,
    IStringLocalizer<NotificationStrings> strings,
    TimeProvider time,
    ILogger<ClimateScheduleAnnouncer> logger)
{
    /// <summary>
    /// Announces every run that starts within <see cref="ClimateScheduleLimits.AnnounceAhead"/> and
    /// has not been yet.
    /// </summary>
    public async Task AnnounceUpcomingAsync(IClimateScheduleRepository schedules, CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        foreach (var schedule in await schedules.GetUnannouncedAsync(now, now + ClimateScheduleLimits.AnnounceAhead, ct))
        {
            var run = DateTime.SpecifyKind(schedule.NextRunUtc!.Value, DateTimeKind.Utc);
            if ((await conditions.CheckAsync(schedule, run, ct)).SkipReason is not null) continue;

            // Marked first, so a restart does not say it again. Edited or skipped since it was read:
            // the next pass looks at it as it is now.
            if (!await schedules.TryClaimAsync(schedule, s => s.AnnouncedRunUtc = s.NextRunUtc, ct)) continue;

            var left = run - now;
            var (title, body) = BuildNotification(schedule, run, left, strings);
            logger.LogInformation("Climate schedule {ScheduleId} runs in {Seconds:0}s; telling the user", schedule.Id, left.TotalSeconds);
            // Too late to skip once it has started, so a device that is offline until then gets none.
            var timeToLive = left > ClimateRunService.MinimumTimeToLive ? left : ClimateRunService.MinimumTimeToLive;
            await pushSender.SendToAllAsync(title, body, ct,
                NotificationCategories.ClimateScheduleSoonFor(schedule.Id, run), schedule.VehicleId, timeToLive);
        }
    }

    /// <summary>
    /// The push saying <paramref name="schedule"/> runs in <paramref name="left"/>, in whole minutes,
    /// at least one. It names the time of this run, which for a schedule before the usual departure
    /// is not the schedule's own start time.
    /// </summary>
    internal static (string Title, string Body) BuildNotification(
        ClimateSchedule schedule, DateTime runUtc, TimeSpan left, IStringLocalizer<NotificationStrings> strings)
    {
        var zone = ZoneTime.FindOrUtc(schedule.TimeZoneId);
        var at = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(runUtc, zone));
        var minutes = Math.Max(1, (int)Math.Ceiling(left.TotalMinutes));
        return (strings["ClimateScheduleSoonTitle"].Value,
            strings["ClimateScheduleSoonBody", minutes, ClimateScheduleRunner.Reference(schedule, at, strings)].Value);
    }
}
