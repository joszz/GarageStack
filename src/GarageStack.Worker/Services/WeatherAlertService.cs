using System.Globalization;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data.Services;
using Microsoft.Extensions.Localization;

namespace GarageStack.Worker.Services;

/// <summary>
/// Warnings that need the weather where the car is parked (WEATHER_ENABLED): rain on its way to a
/// car left with a window open, and frost before the car usually leaves the place it is parked at
/// (<see cref="FrostWarning"/>). A parked car is not polled after its first minutes, so its windows
/// are as its last polls left them, and the weather comes from the forecast for the parked spot.
/// </summary>
public sealed class WeatherAlertService(
    ILogger<WeatherAlertService> logger,
    IServiceScopeFactory scopeFactory,
    IPushSender pushSender,
    IWeatherClient weather,
    IStringLocalizer<NotificationStrings> strings,
    TimeProvider time) : PeriodicBackgroundService(logger)
{
    // As many polls as the parked checks weigh: enough to span ParkedProblem.MinimumDuration.
    private const int StatusReadingsToWeigh = 20;

    protected override string Name => "Weather alerts";

    protected override TimeSpan InitialDelay => TimeSpan.FromMinutes(5);

    // The forecast is hourly and cached for an hour per spot, so four looks an hour cost one request.
    protected override TimeSpan Interval => TimeSpan.FromMinutes(15);

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (weather.Enabled) return base.ExecuteAsync(stoppingToken);

        logger.LogInformation("The weather forecast is off (WEATHER_ENABLED); weather alerts do not run");
        return Task.CompletedTask;
    }

    protected override async Task RunOnceAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var vehicles = scope.ServiceProvider.GetRequiredService<IVehicleRepository>();
        var telemetry = scope.ServiceProvider.GetRequiredService<ITelemetryRepository>();
        var notifications = scope.ServiceProvider.GetRequiredService<INotificationRepository>();
        var departures = scope.ServiceProvider.GetRequiredService<DepartureLookup>();
        var schedules = scope.ServiceProvider.GetRequiredService<IClimateScheduleRepository>();

        foreach (var vehicle in await vehicles.GetAllAsync(ct))
        {
            await CheckVehicleAsync(vehicle, telemetry, notifications, ct);
            await CheckFrostAsync(vehicle, telemetry, notifications, departures, schedules, ct);
        }
    }

    internal async Task CheckVehicleAsync(
        Vehicle vehicle, ITelemetryRepository telemetry, INotificationRepository notifications, CancellationToken ct)
    {
        if (vehicle is not { LastParkedAt: { } parkedAt, ParkedLatitude: { } lat, ParkedLongitude: { } lon }) return;
        if (await telemetry.GetMergedLatestAsync(vehicle.Id, ct) is not { EngineRunning: false }) return;

        var readings = (await telemetry.GetStatusReadingsAsync(vehicle.Id, StatusReadingsToWeigh, ct))
            .Select(r => r with { State = VehicleEquipment.WithoutMissingEquipment(r.State, vehicle) })
            .ToList();
        var open = OpenWindows(readings);
        if (open.Count == 0) return;
        if (await notifications.WasSentSinceAsync(NotificationCategories.RainWindowsOpen, vehicle.Id, parkedAt, ct)) return;

        var now = time.GetUtcNow().UtcDateTime;
        if (await weather.GetForecastAsync(lat, lon, ct) is not { } forecast) return;
        if (RainOnOpenWindows.FirstWetHour(forecast, now) is not { } wet) return;

        var body = strings["RainWindowsOpenBody",
            wet.PrecipitationMm!.Value.ToString("0.#", CultureInfo.CurrentUICulture), string.Join(", ", open)].Value;
        await pushSender.SendToAllAsync(strings["RainWindowsOpenTitle"].Value, body, ct,
            NotificationCategories.RainWindowsOpen, vehicle.Id);
        logger.LogInformation("Vehicle {VehicleId}: rain forecast within the hour with a window open; warned", vehicle.Id);
    }

    internal async Task CheckFrostAsync(
        Vehicle vehicle, ITelemetryRepository telemetry, INotificationRepository notifications,
        DepartureLookup departures, IClimateScheduleRepository schedules, CancellationToken ct)
    {
        if (vehicle is not { LastParkedAt: not null, ParkedLatitude: { } lat, ParkedLongitude: { } lon }) return;
        if (await telemetry.GetMergedLatestAsync(vehicle.Id, ct) is not { EngineRunning: false }) return;

        // The server's own time zone, as the Worker's other daily rules go by: departures are learned
        // per local day, and the time in the warning is on that clock.
        var zone = time.LocalTimeZone;
        var now = time.GetUtcNow().UtcDateTime;
        if (await departures.NextFromParkedPlaceAsync(vehicle, zone, now, ct) is not { } next) return;
        if (!FrostWarning.InWindow(next.DepartureUtc, now)) return;
        // Once per departure: the warning can go out from 14 hours before it, so one sent since then was about this one.
        if (await notifications.WasSentSinceAsync(
                NotificationCategories.FrostWarning, vehicle.Id, next.DepartureUtc - FrostWarning.LatestAhead, ct))
            return;
        if (FrostWarning.Covered(await schedules.ListAsync(vehicle.Id, ct), next.DepartureUtc)) return;
        if (await weather.GetForecastAsync(lat, lon, ct) is not { } forecast) return;
        var coldest = FrostWarning.ColdestC(forecast, now, next.DepartureUtc);
        if (!FrostWarning.IsFrosty(coldest)) return;

        var culture = CultureInfo.CurrentUICulture;
        var leaves = TimeZoneInfo.ConvertTimeFromUtc(next.DepartureUtc, zone).ToString("t", culture);
        // A whole number, so a forecast of -0.4 reads 0 rather than -0.
        var degrees = ((int)Math.Round(coldest!.Value)).ToString(culture);
        var body = strings["FrostWarningBody", degrees, leaves, ClimateScheduleLimits.DefaultLeadMinutes].Value;
        await pushSender.SendToAllAsync(strings["FrostWarningTitle"].Value, body, ct,
            NotificationCategories.FrostWarning, vehicle.Id);
        logger.LogInformation("Vehicle {VehicleId}: frost forecast before its usual departure from place {PlaceId}; warned",
            vehicle.Id, next.Place.Id);
    }

    // The windows the newest poll shows open, once the polls have shown one open for a while: the
    // same rule as the open-window alert, so a window closed again a moment later is not news.
    private List<string> OpenWindows(IReadOnlyList<StatusReading> readings)
    {
        var positions = PushNotificationCheckService.WindowPositions;
        if (!ParkedProblem.Persists(readings, s => positions.Any(p => p.Read(s) == true))) return [];
        return positions
            .Where(p => p.Read(readings[0].State) == true)
            .Select(p => strings[p.ResourceKey].Value)
            .ToList();
    }
}
