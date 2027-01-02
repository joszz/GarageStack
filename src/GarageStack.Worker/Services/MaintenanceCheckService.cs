using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.Extensions.Localization;

namespace GarageStack.Worker.Services;

/// <summary>
/// Says when a maintenance item is due soon or overdue, by date or by the car's odometer, and again
/// every week until the service is logged. Not at night (<see cref="QuietHours"/>).
/// </summary>
public class MaintenanceCheckService(
    ILogger<MaintenanceCheckService> logger,
    IServiceScopeFactory scopeFactory,
    IPushSender pushSender,
    IStringLocalizer<NotificationStrings> strings,
    TimeProvider time) : PeriodicBackgroundService(logger)
{
    private readonly NotificationCooldownGate _cooldownGate = new(TimeSpan.FromDays(7));

    protected override string Name => "Maintenance check";

    // No initial delay: a fresh restart checks immediately rather than waiting a full interval
    // before the first reminder can go out. Every six hours, so at least two rounds a day fall
    // outside the quiet hours, whenever the Worker started.
    protected override TimeSpan Interval => TimeSpan.FromHours(6);

    protected override async Task RunOnceAsync(CancellationToken ct)
    {
        if (QuietHours.AreNow(time)) return;

        using var scope = scopeFactory.CreateScope();
        var maintenance = scope.ServiceProvider.GetRequiredService<IMaintenanceRepository>();
        var notifications = scope.ServiceProvider.GetRequiredService<INotificationRepository>();
        var telemetry = scope.ServiceProvider.GetRequiredService<ITelemetryRepository>();
        var vehicleRepo = scope.ServiceProvider.GetRequiredService<IVehicleRepository>();

        var vehicles = await vehicleRepo.GetAllAsync(ct);
        var now = time.GetUtcNow().UtcDateTime;
        var today = ZoneTime.Today(time);

        // One query for every vehicle's items instead of one query per vehicle (mirrors the
        // grouped-lookup pattern PoiPreCachingService already uses for latest-location data).
        var itemsByVehicle = (await maintenance.ListAllAsync(ct))
            .GroupBy(m => m.VehicleId)
            .ToDictionary(g => g.Key, g => g.ToList());

        await Isolated.ForEachAsync(vehicles, async vehicle =>
        {
            if (!itemsByVehicle.TryGetValue(vehicle.Id, out var items) || items.Count == 0) return;

            var odometerKm = await telemetry.GetOdometerAtAsync(vehicle.Id, now, ct);

            foreach (var item in items)
            {
                var result = MaintenanceDueCalculator.Calculate(
                    item.IntervalKm, item.IntervalMonths,
                    item.LastServiceDate, item.LastServiceOdometerKm,
                    odometerKm, today);

                var alert = BuildAlert(item, result, strings);
                if (alert is null) continue;

                var shouldNotify = await _cooldownGate.ShouldNotifyAsync(
                    vehicle.Vin, vehicle.Id, alert.Value.Category, notifications, ct);
                if (!shouldNotify) continue;

                await pushSender.SendToAllAsync(alert.Value.Title, alert.Value.Body, ct, alert.Value.Category, vehicle.Id);
                logger.LogInformation("Maintenance push sent: {Vin}/{Category} - {Title}",
                    LogRedaction.Vin(vehicle.Vin), alert.Value.Category, alert.Value.Title);
            }
        }, ct);
    }

    internal readonly record struct MaintenanceAlert(string Category, string Title, string Body);

    // Category includes the item id: unlike PushNotificationCheckService's fixed category
    // strings (one alert type per vehicle), maintenance items multiply per vehicle, so a fixed
    // category would let one item's recent notification wrongly suppress another item's alert.
    internal static MaintenanceAlert? BuildAlert(MaintenanceItem item, MaintenanceDueResult result, IStringLocalizer<NotificationStrings> strings) =>
        result.Status switch
        {
            MaintenanceDueStatus.Overdue => new MaintenanceAlert(
                NotificationCategories.MaintenanceOverdue(item.Id),
                strings["MaintenanceOverdueTitle"],
                strings["MaintenanceOverdueBody", item.Name]),
            MaintenanceDueStatus.DueSoon => new MaintenanceAlert(
                NotificationCategories.MaintenanceDueSoon(item.Id),
                strings["MaintenanceDueSoonTitle"],
                strings["MaintenanceDueSoonBody", item.Name]),
            _ => null,
        };
}
