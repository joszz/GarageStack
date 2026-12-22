using System.Globalization;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.Extensions.Localization;

namespace GarageStack.Worker.Services;

/// <summary>
/// Warns when phone fusion finds a trip was driven with none of the car's drivers on board
/// (<see cref="DrivenWithoutKnownPhone"/>): borrowed, taken by a valet, or worse. It comes once
/// the trip's phones have been read, so after the trip rather than during it.
/// </summary>
public sealed class UnknownDriverAlert(
    ILogger<UnknownDriverAlert> logger,
    IVehicleDriverRepository drivers,
    IPushSender pushSender,
    IStringLocalizer<NotificationStrings> strings,
    TimeProvider time)
{
    /// <summary>Sends the warning for the trip <paramref name="work"/> when its fusion <paramref name="result"/> calls for it.</summary>
    public async Task CheckAsync(PhoneFusionWork work, PhoneFusionResult result, DateTime nowUtc, CancellationToken ct)
    {
        if (work.Points.Count == 0) return;
        var started = work.Points[0].RecordedAt;
        if (!DrivenWithoutKnownPhone.IsRecent(work.Points[^1].RecordedAt, nowUtc)) return;
        if (!DrivenWithoutKnownPhone.IsDue(await drivers.ListAsync(work.VehicleId, ct), result)) return;

        // The server's own time zone, as the Worker's other notifications tell the time.
        var at = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(started, DateTimeKind.Utc), time.LocalTimeZone)
            .ToString("t", CultureInfo.CurrentUICulture);
        await pushSender.SendToAllAsync(strings["UnknownDriverTitle"].Value, strings["UnknownDriverBody", at].Value, ct,
            NotificationCategories.UnknownDriver, work.VehicleId);
        logger.LogInformation("Vehicle {VehicleId}: trip {TripId} was driven without any driver's phone on board; warned",
            work.VehicleId, work.TripId);
    }
}
