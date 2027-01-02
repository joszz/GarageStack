using System.Globalization;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace GarageStack.Worker.Services;

/// <summary>
/// Carries out one run of a climate schedule that <see cref="ClimateScheduleService"/> has just
/// claimed: checks it should run, sends its commands one at a time (the car takes one at a time),
/// records how it went and tells the user.
/// </summary>
public sealed class ClimateScheduleRunner(
    IServiceScopeFactory scopeFactory,
    ClimateScheduleConditionReader conditions,
    IVehicleCommandClient commands,
    IPushSender pushSender,
    IStringLocalizer<NotificationStrings> strings,
    TimeProvider time,
    ILogger<ClimateScheduleRunner> logger)
{
    /// <summary>How often a command the car refused as busy goes again (see <see cref="BusyCarRetry"/>).</summary>
    internal const int BusyRetries = BusyCarRetry.Retries;

    /// <summary>The wait before a busy car gets the command again.</summary>
    internal TimeSpan BusyRetryDelay { get; init; } = BusyCarRetry.DefaultDelay;

    /// <summary>
    /// How often a command that starts climate goes again when the car answered that it did not
    /// carry it out (<see cref="CommandAnswer.InstructionFailed"/>). Seen on mornings after the car
    /// slept through the night. The last try goes about 8 minutes after the first.
    /// </summary>
    internal const int InstructionFailedRetries = 3;

    /// <summary>
    /// The wait before such a command goes again: longer than for a busy car, since the car was not
    /// busy but out of reach, and waking it takes more than one command's length.
    /// </summary>
    internal TimeSpan InstructionFailedRetryDelay { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>
    /// How a run went: its outcome, the command that failed or went unanswered, if any, and when
    /// the car switched climate on, if it did.
    /// </summary>
    internal readonly record struct RunResult(
        ClimateScheduleOutcome Outcome, string? FailedCommand, string? Detail, DateTime? ClimateStartedAt = null);

    /// <summary>Runs <paramref name="schedule"/>, as read when it was due, with its vehicle.</summary>
    public async Task RunAsync(ClimateSchedule schedule, CancellationToken ct)
    {
        var check = await conditions.CheckAsync(schedule, time.GetUtcNow().UtcDateTime, ct);
        if (check.ForecastC is { } forecast)
            logger.LogInformation("Climate schedule conditions for vehicle {VehicleId}: no recent reading, forecast says {Temperature} C",
                schedule.VehicleId, forecast);
        if (check.SkipReason is { } skipped)
        {
            logger.LogInformation("Climate schedule {ScheduleId} skipped: {Outcome}", schedule.Id, skipped);
            await RecordAsync(schedule, new RunResult(skipped, null, null), ct);
            return;
        }

        var result = await SendCommandsAsync(schedule, ct);
        logger.LogInformation("Climate schedule {ScheduleId} ran: {Outcome}", schedule.Id, result.Outcome);
        await RecordAsync(schedule, result, ct);
        if (result.ClimateStartedAt is { } startedAt) await StartRunAsync(schedule, startedAt, ct);
        await NotifyAsync(schedule, result, ct);
    }

    // Kept on for the schedule's length from when the car switched climate on, by ClimateRunService
    // from here on. A run that cannot be saved leaves the car's own 10 minutes, not a failed schedule.
    private async Task StartRunAsync(ClimateSchedule schedule, DateTime startedAt, CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            await scope.ServiceProvider.GetRequiredService<IClimateRunRepository>().StartAsync(new ClimateRun
            {
                VehicleId = schedule.VehicleId,
                Mode = schedule.Mode,
                StartedAt = startedAt,
                CycleStartedAt = startedAt,
                Until = startedAt.AddMinutes(schedule.DurationMinutes),
            }, ct);
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.NotifyAsync(PgChannels.ClimateRunChanged,
                schedule.VehicleId.ToString(CultureInfo.InvariantCulture), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Climate schedule {ScheduleId} started climate but its run could not be saved", schedule.Id);
        }
    }

    // Stops at the first command the car refuses or does not answer: a car that is asleep or out
    // of reach takes none of the rest either. A car that is only busy gets the command again first,
    // and so, until climate is on, does one that did not carry it out. Once climate is on the car is
    // awake, and an extra it does not carry out is most likely one it does not have.
    internal async Task<RunResult> SendCommandsAsync(ClimateSchedule schedule, CancellationToken ct)
    {
        DateTime? startedAt = null;
        foreach (var step in ClimateSchedulePlan.For(schedule))
        {
            var answer = await SendStepAsync(schedule, step, retryFailed: startedAt is null, ct);
            if (answer is { Answered: true, Success: true })
            {
                if (step.Command == ClimateSchedulePlan.ClimateCommand) startedAt = time.GetUtcNow().UtcDateTime;
                continue;
            }

            var outcome = startedAt is not null ? ClimateScheduleOutcome.Started
                : answer.Answered ? ClimateScheduleOutcome.Failed
                : ClimateScheduleOutcome.Unconfirmed;
            return new RunResult(outcome, step.Command, answer.Detail, startedAt);
        }

        return new RunResult(ClimateScheduleOutcome.Started, null, null, startedAt);
    }

    private async Task<CommandAnswer> SendStepAsync(
        ClimateSchedule schedule, ScheduledCommand step, bool retryFailed, CancellationToken ct)
    {
        // Until the car's account is known, no command can be addressed to it.
        if (schedule.Vehicle.SaicUser is null) return new CommandAnswer(true, false, null);

        for (var retry = 1; ; retry++)
        {
            var answer = await commands.SendWhenFreeAsync(schedule.Vehicle.Vin, step.Command, step.Value, BusyRetryDelay, time,
                busyRetry => logger.LogInformation(
                    "Climate schedule {ScheduleId}: the car was busy, sending {Command} again in {Seconds}s ({Retry}/{Retries})",
                    schedule.Id, step.Command, BusyRetryDelay.TotalSeconds, busyRetry, BusyRetries),
                ct);
            if (!retryFailed || !answer.InstructionFailed || retry > InstructionFailedRetries) return answer;

            logger.LogInformation(
                "Climate schedule {ScheduleId}: the car did not carry out {Command}, sending it again in {Seconds}s ({Retry}/{Retries})",
                schedule.Id, step.Command, InstructionFailedRetryDelay.TotalSeconds, retry, InstructionFailedRetries);
            await Task.Delay(InstructionFailedRetryDelay, time, ct);
        }
    }

    private async Task RecordAsync(ClimateSchedule schedule, RunResult result, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var schedules = scope.ServiceProvider.GetRequiredService<IClimateScheduleRepository>();
        await schedules.UpdateAsync(schedule.VehicleId, schedule.Id, s =>
        {
            s.LastRunOutcome = result.Outcome;
            s.LastRunFailedCommand = result.FailedCommand;
            s.LastRunDetail = result.Detail.Truncate(ClimateScheduleLimits.DetailMaxLength);
        }, ct);
    }

    private async Task NotifyAsync(ClimateSchedule schedule, RunResult result, CancellationToken ct)
    {
        if (BuildNotification(schedule, result, strings) is not { } notification) return;
        // Only a run that started climate offers to switch it off again.
        var category = result.Outcome == ClimateScheduleOutcome.Started
            ? NotificationCategories.ClimateScheduleStarted
            : NotificationCategories.ClimateSchedule;
        await pushSender.SendToAllAsync(notification.Title, notification.Body, ct, category, schedule.VehicleId);
    }

    /// <summary>
    /// The push for a run, or null for one that ran nothing (skipped). <paramref name="schedule"/>
    /// is as read when it was due, so its next run is the one this is about.
    /// </summary>
    internal static (string Title, string Body)? BuildNotification(
        ClimateSchedule schedule, RunResult result, IStringLocalizer<NotificationStrings> strings)
    {
        var reference = Reference(schedule, schedule.NextRunUtc, strings);

        (string Title, string Body)? Text(string title, LocalizedString body) => (strings[title].Value, body.Value);

        return result.Outcome switch
        {
            ClimateScheduleOutcome.Started when result.FailedCommand is { } extra => Text(
                "ClimateScheduleStartedTitle",
                strings["ClimateScheduleStartedPartlyBody", reference, CommandName(extra, strings)]),
            ClimateScheduleOutcome.Started => Text(
                "ClimateScheduleStartedTitle",
                strings["ClimateScheduleStartedBody", reference]),
            ClimateScheduleOutcome.Failed => Text(
                "ClimateScheduleFailedTitle",
                result.Detail is { } detail
                    ? strings["ClimateScheduleFailedBodyWithDetail", reference, CommandReason.Describe(detail, strings)]
                    : strings["ClimateScheduleFailedBody", reference]),
            ClimateScheduleOutcome.Unconfirmed => Text(
                "ClimateScheduleNoAnswerTitle",
                strings["ClimateScheduleNoAnswerBody", reference]),
            _ => null,
        };
    }

    /// <summary>
    /// The schedule as a push names it: by its name, if it has one, and the time of the run it is
    /// about, which for a schedule before the usual departure is not the schedule's own start time.
    /// </summary>
    internal static string Reference(ClimateSchedule schedule, DateTime? runUtc, IStringLocalizer<NotificationStrings> strings)
    {
        var at = runUtc is { } run
            ? TimeOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.SpecifyKind(run, DateTimeKind.Utc), ZoneTime.FindOrUtc(schedule.TimeZoneId)))
            : schedule.StartTime;
        var time = TimeOfDayText.ToText(at);
        return schedule.Name is { } name
            ? strings["ClimateScheduleRefNamed", name, time].Value
            : strings["ClimateScheduleRef", time].Value;
    }

    // Only the extras can fail after climate started, so only they need a name.
    private static string CommandName(string command, IStringLocalizer<NotificationStrings> strings) => strings[command switch
    {
        "rear-defroster" => "ClimateScheduleCommandRearDefroster",
        "seat-left" => "ClimateScheduleCommandSeatLeft",
        "seat-right" => "ClimateScheduleCommandSeatRight",
        _ => "ClimateScheduleCommandTemperature",
    }].Value;
}
