using System.IO.Compression;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Api.Services;

/// <summary>
/// Everything GarageStack keeps, in one zip: per car its trips, maintenance with its history,
/// climate schedules, commute places and every telemetry row, and besides those the notifications
/// and the account's settings. Telemetry is a CSV a spreadsheet opens; the rest is JSON.
/// </summary>
internal sealed class DataExport(
    IVehicleRepository vehicles,
    ITelemetryRepository telemetry,
    ITripRepository trips,
    IMaintenanceRepository maintenance,
    IReminderRepository reminders,
    IClimateScheduleRepository schedules,
    ICommutePlaceRepository places,
    IVehicleDriverRepository drivers,
    IVehicleTyresRepository tyres,
    IWorldRepository world,
    INotificationRepository notifications,
    IUserSettingsRepository settings,
    IPhoneFusionRepository phones,
    IPhonePositionRepository phonePositions,
    TimeProvider clock)
{
    // Further back than any car GarageStack has ever recorded, and forward past today.
    private static readonly DateTime Beginning = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Writes the zip to <paramref name="target"/>, which stays open.</summary>
    public async Task WriteAsync(Stream target, string? accountKey, CancellationToken ct)
    {
        using var zip = new ZipArchive(target, ZipArchiveMode.Create, leaveOpen: true);
        var cars = await vehicles.GetAllAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var end = now.AddDays(1);

        await ZipExport.WriteJsonAsync(zip, "export.json", new
        {
            exportedAt = now,
            version = ZipExport.AppVersion,
            vehicles = cars.Select(c => c.Vin),
            contents = new Dictionary<string, string>
            {
                ["settings.json"] = "The settings of the account that made the export, by section",
                ["notifications.json"] = "The notifications in the bell, archived ones included",
                ["vehicles/{vin}/vehicle.json"] = "The car as GarageStack knows it",
                ["vehicles/{vin}/trips.json"] = "Every saved trip, with its places, odometer readings, purpose, notes and driver",
                ["vehicles/{vin}/drivers.json"] = "The car's drivers and the phones they carry",
                ["vehicles/{vin}/tyre-set.json"] = "Which tyres are on the car, and the maintenance item a swap is logged under",
                ["vehicles/{vin}/maintenance.json"] = "Maintenance items, each with its service history",
                ["vehicles/{vin}/reminders.json"] = "Your own reminders",
                ["vehicles/{vin}/climate-schedules.json"] = "Climate schedules",
                ["vehicles/{vin}/commute-places.json"] = "Home, work and other places, with the purpose of an other place",
                ["vehicles/{vin}/phone-trackers.json"] = "Linked Dawarich trackers, without credentials",
                ["vehicles/{vin}/phone-positions.json"] = "Positions the installed app sent from a phone in the last 30 days",
                ["vehicles/{vin}/routes/{id}.json"] = "Saved route points including phone points and the original route when edited",
                ["vehicles/{vin}/my-world.json"] = "What you added to My world: notes and photos of towns, collections, and the titles, styles and photos of the album",
                ["vehicles/{vin}/my-world/{id}.jpg"] = "Those photos, by the id my-world.json names (.png and .webp too)",
                ["vehicles/{vin}/telemetry.csv"] = "Every telemetry row, oldest first, as recorded",
            },
        }, ct);

        if (accountKey is not null)
            await ZipExport.WriteJsonAsync(zip, "settings.json", await settings.GetAsync(accountKey, ct), ct);
        await ZipExport.WriteJsonAsync(zip, "notifications.json", await notifications.ListAsync(int.MaxValue, ct), ct);

        foreach (var car in cars)
        {
            var folder = $"vehicles/{car.Vin}";
            await ZipExport.WriteJsonAsync(zip, $"{folder}/vehicle.json", new
            {
                car.Vin,
                car.Model,
                car.LicensePlate,
                HasPowerTailgate = VehicleEquipment.HasPowerTailgate(car),
                HasSteeringWheelHeating = VehicleEquipment.HasSteeringWheelHeating(car),
                HasSunroof = VehicleEquipment.HasSunroof(car),
                vehicleType = VehicleTypeHelper.GetVehicleType(car),
                car.Settings,
                car.AutoLock,
                car.CreatedAt,
                car.LastParkedAt,
                car.ParkedLatitude,
                car.ParkedLongitude,
            }, ct);
            var log = await trips.GetLogAsync(car.Id, Beginning, end, ct);
            await ZipExport.WriteJsonAsync(zip, $"{folder}/trips.json", log, ct);
            await ZipExport.WriteJsonAsync(zip, $"{folder}/phone-trackers.json", await phones.ListAsync(car.Id, ct), ct);
            await ZipExport.WriteJsonAsync(zip, $"{folder}/phone-positions.json",
                (await phonePositions.ListAsync(car.Id, ct)).Select(p => new
                {
                    p.TrackerId,
                    p.RecordedAt,
                    p.Latitude,
                    p.Longitude,
                    p.AccuracyM,
                    p.SpeedKmh,
                }), ct);
            // One read for every route: the trip editor's lookups per trip would cost a handful of
            // queries each, and a trip that cannot be read must not break the zip half way.
            await foreach (var route in trips.GetRoutesAsync(car.Id, Beginning, end, ct))
                await ZipExport.WriteJsonAsync(zip, $"{folder}/routes/{route.Id}.json", route, ct);

            var items = await maintenance.ListAsync(car.Id, ct);
            var withHistory = new List<object>(items.Count);
            foreach (var item in items)
            {
                var history = await maintenance.GetLogAsync(car.Id, item.Id, ct) ?? [];
                withHistory.Add(new
                {
                    item.Id,
                    item.Name,
                    item.Notes,
                    item.IntervalKm,
                    item.IntervalMonths,
                    item.LastServiceDate,
                    item.LastServiceOdometerKm,
                    item.CreatedAt,
                    history = history.Select(h => new { h.PerformedAt, h.OdometerKm, h.Notes, h.Cost, h.CreatedAt }),
                });
            }
            await ZipExport.WriteJsonAsync(zip, $"{folder}/maintenance.json", withHistory, ct);

            await ZipExport.WriteJsonAsync(zip, $"{folder}/reminders.json",
                (await reminders.ListAsync(car.Id, ct)).Select(r => new { r.Id, r.Name, r.Notes, r.DueOn, r.RepeatMonths, r.CreatedAt }), ct);

            var carSchedules = await schedules.ListAsync(car.Id, ct);
            await ZipExport.WriteJsonAsync(zip, $"{folder}/climate-schedules.json", carSchedules.Select(s => new
            {
                s.Id,
                s.Name,
                s.Enabled,
                s.StartTime,
                s.Days,
                s.TimeZoneId,
                s.Mode,
                s.TemperatureC,
                s.RearDefroster,
                s.SeatLeftLevel,
                s.SeatRightLevel,
                s.OnlyBelowC,
                s.OnlyAboveC,
                s.DurationMinutes,
                s.DepartureLeadMinutes,
                s.PlaceId,
            }), ct);

            var carPlaces = await places.ListAsync(car.Id, ct);
            await ZipExport.WriteJsonAsync(zip, $"{folder}/commute-places.json", carPlaces.Select(p => new
            {
                // The id a climate schedule's PlaceId names.
                p.Id,
                p.Kind,
                p.Label,
                p.Latitude,
                p.Longitude,
                p.RadiusMeters,
                p.Purpose,
                p.Notify,
                p.PlugInBelowPercent,
            }), ct);

            await ZipExport.WriteJsonAsync(zip, $"{folder}/drivers.json", (await drivers.ListAsync(car.Id, ct)).Select(d => new
            {
                // The id a trip's DriverId names.
                d.Id,
                d.Name,
                d.TrackerIds,
            }), ct);

            var tyreSet = await tyres.GetAsync(car.Id, ct);
            await ZipExport.WriteJsonAsync(zip, $"{folder}/tyre-set.json", new
            {
                Fitted = VehicleTyres.NameOf(tyreSet.Fitted),
                tyreSet.FittedAt,
                tyreSet.LogItemId,
            }, ct);

            await ZipExport.WriteJsonAsync(zip, $"{folder}/my-world.json", new
            {
                // A town by its country, region and name, and what OpenStreetMap calls its boundary.
                towns = (await world.ListMarksAsync(car.Id, ct)).Select(m => new { Town = m.TownKey, m.Kind, m.Note, m.PhotoId }),
                collections = (await world.ListCollectionsAsync(car.Id, ct)).Select(c => new { c.Name, Towns = c.TownKeys }),
                album = (await world.ListKeepsakesAsync(car.Id, ct)).Select(k => new { k.TripId, k.Title, k.Style, k.PhotoId, k.IsLeftOut }),
            }, ct);
            // One at a time, so a full album is never in memory at once.
            foreach (var id in await world.ListPhotoIdsAsync(car.Id, ct))
            {
                if (await world.GetPhotoAsync(car.Id, id, ct) is not { } photo) continue;
                var extension = photo.ContentType == "image/jpeg" ? "jpg" : photo.ContentType["image/".Length..];
                await ZipExport.WriteBytesAsync(zip, $"{folder}/my-world/{id}.{extension}", photo.Content, ct);
            }

            await ZipExport.WriteCsvAsync(zip, $"{folder}/telemetry.csv", ZipExport.TelemetryColumns, telemetry.StreamAllAsync(car.Id, ct: ct), ct);
        }
    }
}
