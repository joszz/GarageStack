using System.Globalization;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace GarageStack.Data.Demo;

/// <summary>
/// Fills the in-memory demo database with the demo cars and, for each, a handful of maintenance
/// items in various due states, climate schedules, saved places and the weekly summary the Worker
/// would have sent, so those pages and their dashboard cards have something to show. The first car also gets an RDW
/// lookup (with the two notifications the Worker would have sent about it); the second has no plate,
/// so its RDW card shows the field to enter one. Each car's differ, so switching cars shows it.
/// Telemetry and trips come from the in-memory demo repositories instead.
/// </summary>
public static class DemoSeeder
{
    /// <param name="db">The in-memory demo database.</param>
    /// <param name="rdwEnabled">Whether to seed the RDW lookup and its notifications: not when RDW_ENABLED=false.</param>
    /// <param name="demo">Which cars to seed; the one ZS EV when null.</param>
    /// <param name="ct">Cancels the seeding.</param>
    /// <param name="weatherEnabled">Whether to seed the weather notifications: not when WEATHER_ENABLED=false.</param>
    public static async Task SeedAsync(
        AppDbContext db, bool rdwEnabled = true, DemoOptions? demo = null, CancellationToken ct = default,
        bool weatherEnabled = true)
    {
        await db.Database.EnsureCreatedAsync(ct);

        var vehicles = (demo ?? new DemoOptions(SecondVehicle: false)).Vehicles;
        if (!await db.Vehicles.AnyAsync(ct))
        {
            db.Vehicles.AddRange(vehicles);
            await db.SaveChangesAsync(ct);
        }

        if (!await db.AutoLockRules.AnyAsync(ct))
            await SeedAutoLockAsync(db, ct);

        if (rdwEnabled && !await db.RdwVehicleInfos.AnyAsync(ct))
            await SeedRdwAsync(db, ct);

        if (weatherEnabled && !await db.AppNotifications.AnyAsync(n => n.Category == NotificationCategories.RainWindowsOpen, ct))
            await SeedRainWarningAsync(db, ct);
        if (weatherEnabled && !await db.AppNotifications.AnyAsync(n => n.Category == NotificationCategories.FrostWarning, ct))
            await SeedFrostWarningAsync(db, ct);
        if (!await db.VehicleTyres.AnyAsync(ct))
            await SeedTyresAsync(db, weatherEnabled, ct);
        if (!await db.AppNotifications.AnyAsync(n => n.Category == NotificationCategories.NotPluggedIn, ct))
            await SeedPlugInReminderAsync(db, ct);
        if (!await db.AppNotifications.AnyAsync(n => n.Category == NotificationCategories.ChargeForDeparture, ct))
            await SeedChargeForDepartureAsync(db, ct);
        if (!await db.AppNotifications.AnyAsync(n => n.Category == NotificationCategories.UnknownDriver, ct))
            await SeedUnknownDriverAsync(db, ct);

        foreach (var vehicle in vehicles)
        {
            if (!await db.AppNotifications.AnyAsync(n => n.Category == NotificationCategories.WeeklySummary && n.VehicleId == vehicle.Id, ct))
                await SeedWeeklySummaryAsync(db, DemoCars.For(vehicle.Id), ct);
            if (!await db.FavouriteRoutes.AnyAsync(r => r.VehicleId == vehicle.Id, ct))
                await SeedFavouriteRoutesAsync(db, DemoCars.For(vehicle.Id), vehicle.Id, ct);
            if (!await db.CommutePlaces.AnyAsync(p => p.VehicleId == vehicle.Id, ct))
                await SeedPlacesAsync(db, DemoCars.For(vehicle.Id), vehicle.Id, ct);
            if (!await db.VehicleDrivers.AnyAsync(d => d.VehicleId == vehicle.Id, ct))
                await SeedDriversAsync(db, DemoCars.For(vehicle.Id), vehicle.Id, ct);
        }

        // After the places: the ZS's work schedule starts before it usually leaves home.
        if (!await db.ClimateSchedules.AnyAsync(ct))
            await SeedClimateSchedulesAsync(db, vehicles, ct);

        if (vehicles.Any(v => v.Id == DemoVehicleRepository.SecondDemoVehicle.Id)
            && !await db.AppNotifications.AnyAsync(n => n.VehicleId == DemoVehicleRepository.SecondDemoVehicle.Id
                && n.Category == NotificationCategories.ChargingComplete, ct))
            await SeedHsPhevChargedAsync(db, ct);

        if (!await db.Reminders.AnyAsync(ct))
            await SeedRemindersAsync(db, ct);

        if (!await db.Webhooks.AnyAsync(ct))
            await SeedWebhookAsync(db, ct);

        if (await db.MaintenanceItems.AnyAsync(ct))
            return;

        await SeedZsEvMaintenanceAsync(db, ct);
        if (vehicles.Any(v => v.Id == DemoVehicleRepository.SecondDemoVehicle.Id))
            await SeedHsPhevMaintenanceAsync(db, ct);
    }

    /// <summary>
    /// Labels each car's demo trips by its saved places and drivers, as the API does after every
    /// change to them: the demo trips start with only the purposes a visitor would have chosen, and
    /// nobody driving them.
    /// </summary>
    /// <param name="vehicles">The demo cars running, as <see cref="DemoOptions.Vehicles"/> gives them.</param>
    /// <param name="places">Reads each car's places, as the API lists them.</param>
    /// <param name="drivers">Reads each car's drivers, as the API lists them.</param>
    /// <param name="trips">The demo trip repository, whose unclassified trips get labelled.</param>
    /// <param name="ct">Cancels the labelling.</param>
    public static async Task LabelTripsAsync(
        IEnumerable<Vehicle> vehicles, ICommutePlaceRepository places, IVehicleDriverRepository drivers, ITripRepository trips,
        CancellationToken ct = default)
    {
        foreach (var vehicle in vehicles)
        {
            await trips.RelabelCommutesAsync(vehicle.Id, await places.ListAsync(vehicle.Id, ct), ct);
            await trips.RelabelDriversAsync(vehicle.Id, await drivers.ListAsync(vehicle.Id, ct), ct);
        }
    }

    private static async Task SeedDriversAsync(AppDbContext db, DemoCar car, int vehicleId, CancellationToken ct)
    {
        db.VehicleDrivers.AddRange(car.Drivers.Select(driver => new VehicleDriver
        {
            VehicleId = vehicleId,
            Name = driver.Name,
            TrackerIds = [driver.Phone],
        }));
        await db.SaveChangesAsync(ct);
    }

    private static async Task SeedPlacesAsync(AppDbContext db, DemoCar car, int vehicleId, CancellationToken ct)
    {
        db.CommutePlaces.AddRange(car.Places.Select(place => new CommutePlace
        {
            VehicleId = vehicleId,
            Kind = place.Kind,
            Label = place.Label,
            Purpose = place.Purpose,
            Latitude = place.At.Latitude,
            Longitude = place.At.Longitude,
            PlugInBelowPercent = place.PlugInBelowPercent,
        }));
        await db.SaveChangesAsync(ct);
    }

    private static async Task SeedFavouriteRoutesAsync(AppDbContext db, DemoCar car, int vehicleId, CancellationToken ct)
    {
        db.FavouriteRoutes.AddRange(car.FavouriteRoutes.Select(route => new FavouriteRoute
        {
            VehicleId = vehicleId,
            Name = route.Name,
            StartLatitude = route.Start.Latitude,
            StartLongitude = route.Start.Longitude,
            EndLatitude = route.End.Latitude,
            EndLongitude = route.End.Longitude,
        }));
        await db.SaveChangesAsync(ct);
    }

    // One in Home Assistant that delivered a while ago. A test always arrives (DemoWebhookSender).
    private static async Task SeedWebhookAsync(AppDbContext db, CancellationToken ct)
    {
        db.Webhooks.Add(new Webhook
        {
            Name = "Home Assistant",
            Url = "http://homeassistant.example:8123/api/webhook/garagestack-demo",
            Secret = WebhookSignature.NewSecret(),
            Categories = [NotificationCategories.UnlockedParked, NotificationCategories.ChargingComplete],
            CreatedAt = DateTime.UtcNow.AddDays(-20),
            LastAttemptAt = DateTime.UtcNow.AddHours(-3),
            LastDelivered = true,
            LastStatusCode = 200,
        });
        await db.SaveChangesAsync(ct);
    }

    // One within the week, so the planner's week and the bell have it, and one that comes back every year.
    private static async Task SeedRemindersAsync(AppDbContext db, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        db.Reminders.AddRange(
            new Reminder
            {
                VehicleId = DemoVehicleRepository.DemoVehicle.Id,
                Name = "Winter tyres on",
                Notes = "Garage De Vries, 09:00. The set is in the shed.",
                DueOn = today.AddDays(3),
            },
            new Reminder
            {
                VehicleId = DemoVehicleRepository.DemoVehicle.Id,
                Name = "Renew the insurance",
                Notes = "Compare prices first.",
                DueOn = today.AddDays(75),
                RepeatMonths = 12,
            });
        await db.SaveChangesAsync(ct);
    }

    private static async Task SeedZsEvMaintenanceAsync(AppDbContext db, CancellationToken ct)
    {
        var vehicleId = DemoVehicleRepository.DemoVehicle.Id;
        var oilChange = new MaintenanceItem
        {
            VehicleId = vehicleId,
            Name = "Oil change",
            IntervalKm = 15_000,
            IntervalMonths = 12,
            LastServiceDate = DateTime.UtcNow.AddMonths(-7),
            LastServiceOdometerKm = 15_000,
        };
        var tyreRotation = new MaintenanceItem
        {
            VehicleId = vehicleId,
            Name = "Tyre rotation",
            IntervalKm = 10_000,
            LastServiceDate = DateTime.UtcNow.AddMonths(-4),
            LastServiceOdometerKm = 15_500,
        };
        var majorService = new MaintenanceItem
        {
            VehicleId = vehicleId,
            Name = "Major service",
            IntervalKm = 60_000,
            IntervalMonths = 60,
            LastServiceDate = DateTime.UtcNow.AddMonths(-61),
            LastServiceOdometerKm = 0,
        };
        var cabinFilter = new MaintenanceItem
        {
            VehicleId = vehicleId,
            Name = "Cabin air filter",
            IntervalKm = 15_000,
        };

        db.MaintenanceItems.AddRange(oilChange, tyreRotation, majorService, cabinFilter);
        await db.SaveChangesAsync(ct);

        // One log entry per item that has a service history, mirroring its baseline, with what it
        // cost so the costs card has something to add up; the oil change also has the one before.
        await AddServiceLogAsync(db, new Dictionary<MaintenanceItem, decimal>
        {
            [oilChange] = 129.50m,
            [tyreRotation] = 45m,
            [majorService] = 685m,
        }, ct);
        db.MaintenanceLogEntries.Add(new MaintenanceLogEntry
        {
            MaintenanceItemId = oilChange.Id,
            PerformedAt = oilChange.LastServiceDate!.Value.AddMonths(-12),
            OdometerKm = oilChange.LastServiceOdometerKm - 15_000,
            Cost = 118.75m,
        });
        await db.SaveChangesAsync(ct);
    }

    // The plug-in hybrid has an engine to look after as well, and fewer kilometres on it: its
    // service is nearly due by the calendar, its brake fluid overdue.
    private static async Task SeedHsPhevMaintenanceAsync(AppDbContext db, CancellationToken ct)
    {
        var vehicleId = DemoVehicleRepository.SecondDemoVehicle.Id;
        var service = new MaintenanceItem
        {
            VehicleId = vehicleId,
            Name = "Annual service",
            IntervalKm = 20_000,
            IntervalMonths = 12,
            LastServiceDate = DateTime.UtcNow.AddMonths(-11),
            LastServiceOdometerKm = 6_100,
        };
        var brakeFluid = new MaintenanceItem
        {
            VehicleId = vehicleId,
            Name = "Brake fluid",
            IntervalMonths = 24,
            LastServiceDate = DateTime.UtcNow.AddMonths(-25),
            LastServiceOdometerKm = 1_200,
        };
        var wiperBlades = new MaintenanceItem
        {
            VehicleId = vehicleId,
            Name = "Wiper blades",
            IntervalMonths = 12,
            LastServiceDate = DateTime.UtcNow.AddMonths(-2),
            LastServiceOdometerKm = 16_900,
        };

        db.MaintenanceItems.AddRange(service, brakeFluid, wiperBlades);
        await db.SaveChangesAsync(ct);

        await AddServiceLogAsync(db, new Dictionary<MaintenanceItem, decimal>
        {
            [service] = 349m,
            [brakeFluid] = 79m,
            [wiperBlades] = 32.95m,
        }, ct);
    }

    private static async Task AddServiceLogAsync(AppDbContext db, Dictionary<MaintenanceItem, decimal> costs, CancellationToken ct)
    {
        db.MaintenanceLogEntries.AddRange(
            costs.Select(cost => new MaintenanceLogEntry
            {
                MaintenanceItemId = cost.Key.Id,
                PerformedAt = cost.Key.LastServiceDate!.Value,
                OdometerKm = cost.Key.LastServiceOdometerKm,
                Cost = cost.Value,
            }));
        await db.SaveChangesAsync(ct);
    }

    // What the RDW lookup and the Worker's round after it would have left: the recall seen three
    // days ago and pushed then, and the APK's month notice, sent nine days before the three weeks
    // it has left now. There is no Worker in demo mode, so the texts are the English ones it sends.
    private static async Task SeedRdwAsync(AppDbContext db, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var vehicle = DemoVehicleRepository.DemoVehicle;
        var registration = DemoRdwClient.Registration(now);
        var seenAt = now.AddDays(-3);
        var recalls = RdwRecalls.Merge([], DemoRdwClient.Statuses, DemoRdwClient.Details, seenAt)
            .Select(r => r.IsOpen ? r with { NotifiedAt = seenAt } : r)
            .ToList();

        db.RdwVehicleInfos.Add(new RdwVehicleInfo
        {
            VehicleId = vehicle.Id,
            LicensePlate = vehicle.LicensePlate!,
            Found = true,
            Make = registration.Make,
            Model = registration.Model,
            ApkExpiresOn = registration.ApkExpiresOn,
            WamInsured = registration.WamInsured,
            OpenRecallIndicator = registration.OpenRecallIndicator,
            RecallsJson = RdwRecalls.Serialize(recalls),
            FetchedAt = now.AddHours(-2),
        });

        var openRecall = recalls.First(r => r.IsOpen);
        db.AppNotifications.AddRange(
            new AppNotification
            {
                Title = "Open recall",
                Body = $"The RDW lists an open recall ({openRecall.Code}): {openRecall.Defect}",
                CreatedAt = seenAt,
                Category = NotificationCategories.RdwRecall(openRecall.Code),
                VehicleId = vehicle.Id,
            },
            new AppNotification
            {
                Title = "APK due soon",
                Body = $"The APK runs out on {registration.ApkExpiresOn:dd-MM-yyyy}, in {ApkReminder.MonthNoticeDays} days.",
                CreatedAt = now.AddDays(-(ApkReminder.MonthNoticeDays - DemoRdwClient.ApkDaysLeft)),
                Category = NotificationCategories.RdwApkDue(ApkReminder.MonthNoticeDays, registration.ApkExpiresOn!.Value),
                VehicleId = vehicle.Id,
            });
        await db.SaveChangesAsync(ct);
    }

    // The second car charges at home every evening, so the bell has something of its own to show
    // when it is filtered to that car. Only with the second car: one car's bell stays as it was.
    private static async Task SeedHsPhevChargedAsync(AppDbContext db, CancellationToken ct)
    {
        db.AppNotifications.Add(new AppNotification
        {
            Title = "Charging Complete",
            Body = "Your car has finished charging (SOC: 100%)",
            CreatedAt = DateTime.UtcNow.Date.AddHours(-2),
            Category = NotificationCategories.ChargingComplete,
            VehicleId = DemoVehicleRepository.SecondDemoVehicle.Id,
        });
        await db.SaveChangesAsync(ct);
    }

    // What the Worker's DrivingSummaryService would have sent this Monday about a demo car's past
    // week, from the same trips and history the trip log and statistics show, in the English it
    // sends. It shows once a device switches the weekly summary on, as a real one does.
    private static async Task SeedWeeklySummaryAsync(AppDbContext db, DemoCar car, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var (from, to) = (monday.AddDays(-7), monday.AddDays(-1));
        var (start, end) = DailyStatsBuilder.UtcRange(from, to, TimeZoneInfo.Utc);

        var builder = new DailyStatsBuilder(TimeZoneInfo.Utc, from, to, today);
        foreach (var snapshot in car.History.Snapshots.Where(s => s.RecordedAt < end))
            builder.Add(TelemetryHistoryPoint.FromSnapshot(snapshot));
        var trips = car.Trips.All
            .Where(t => t.Id is not null && t.StartedAt >= start && t.StartedAt < end)
            .Select(t => t.ToSummary())
            .ToList();
        var figures = DrivingSummary.Build(trips, builder.Build(), VehicleTypeHelper.GetVehicleType(car.Vehicle));
        if (!figures.HasDriving) return;

        var en = System.Globalization.CultureInfo.GetCultureInfo("en");
        List<string> parts = [figures.Trips == 1 ? "1 trip" : $"{figures.Trips} trips", string.Format(en, "{0:N1} kWh", figures.EnergyKwh)];
        if (figures.PerHundredKm is { } perHundred) parts.Add(string.Format(en, "{0:N1} kWh/100 km", perHundred));

        db.AppNotifications.Add(new AppNotification
        {
            Title = string.Format(en, "Your week: {0:N0} km", figures.DistanceKm),
            Body = string.Join(" · ", parts),
            CreatedAt = monday.ToDateTime(new TimeOnly(8, 0), DateTimeKind.Utc) is var sent && sent < DateTime.UtcNow
                ? sent
                : DateTime.UtcNow,
            Category = NotificationCategories.WeeklySummary,
            VehicleId = car.Vehicle.Id,
        });
        await db.SaveChangesAsync(ct);
    }

    // Nothing runs them in demo mode (there is no Worker), so their next run is only what the
    // page shows. The ZS warms up for work on weekdays and defrosts on frosty mornings; the HS
    // warms up for the weekend.
    private static async Task SeedClimateSchedulesAsync(AppDbContext db, IReadOnlyList<Vehicle> vehicles, CancellationToken ct)
    {
        const string zoneId = "Europe/Amsterdam";
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(zoneId, out var zone)) return;

        var weekdays = ClimateScheduleDays.Monday | ClimateScheduleDays.Tuesday | ClimateScheduleDays.Wednesday
            | ClimateScheduleDays.Thursday | ClimateScheduleDays.Friday;
        var home = await db.CommutePlaces.FirstOrDefaultAsync(
            p => p.VehicleId == DemoVehicleRepository.DemoVehicle.Id && p.Kind == CommutePlaceKind.Home, ct);
        List<ClimateSchedule> schedules =
        [
            new()
            {
                VehicleId = DemoVehicleRepository.DemoVehicle.Id,
                Name = "Work",
                StartTime = new TimeOnly(7, 30),
                // A quarter of an hour before the car usually leaves home (DemoDepartureSource).
                DepartureLeadMinutes = home is null ? null : ClimateScheduleLimits.DefaultLeadMinutes,
                PlaceId = home?.Id,
                Place = home,
                Days = weekdays,
                TimeZoneId = zoneId,
                Mode = ClimateScheduleMode.On,
                TemperatureC = 21,
                SeatLeftLevel = 2,
                DurationMinutes = 30,
                LastRunAt = DateTime.UtcNow.AddDays(-1),
                LastRunOutcome = ClimateScheduleOutcome.Started,
            },
            new()
            {
                VehicleId = DemoVehicleRepository.DemoVehicle.Id,
                StartTime = new TimeOnly(8, 15),
                Days = ClimateScheduleDays.None,
                TimeZoneId = zoneId,
                Mode = ClimateScheduleMode.FrontDefrost,
                RearDefroster = true,
                OnlyBelowC = 3,
            },
        ];
        if (vehicles.Any(v => v.Id == DemoVehicleRepository.SecondDemoVehicle.Id))
        {
            schedules.Add(new()
            {
                VehicleId = DemoVehicleRepository.SecondDemoVehicle.Id,
                Name = "Weekend",
                StartTime = new TimeOnly(9, 45),
                Days = ClimateScheduleDays.Saturday | ClimateScheduleDays.Sunday,
                TimeZoneId = zoneId,
                Mode = ClimateScheduleMode.On,
                TemperatureC = 20,
                LastRunAt = DateTime.UtcNow.AddDays(-6),
                LastRunOutcome = ClimateScheduleOutcome.Started,
            });
        }
        var now = DateTime.UtcNow;
        foreach (var schedule in schedules)
        {
            var usual = schedule.Place is { } place
                ? DeparturePattern.Learn(
                    await new DemoDepartureSource().DeparturesAsync(place, now - DeparturePattern.History - TimeSpan.FromDays(1), now, ct),
                    zone, now)
                : null;
            schedule.NextRunUtc = ClimateScheduleCalendar.NextRunUtc(schedule, zone, now, usual);
        }

        db.ClimateSchedules.AddRange(schedules);
        await db.SaveChangesAsync(ct);
    }

    // The ZS was left with a window open yesterday afternoon as a shower came over: the push the
    // Worker sent (nothing runs it in demo mode, so the bell shows the one it would have).
    private static async Task SeedRainWarningAsync(AppDbContext db, CancellationToken ct)
    {
        db.AppNotifications.Add(new AppNotification
        {
            Title = "Rain on an Open Window",
            Body = "Rain is forecast within the hour (1.4 mm) and a window is open: passenger",
            CreatedAt = DateTime.UtcNow.Date.AddDays(-1).AddHours(DemoWeatherClient.ShowerStartsHourUtc).AddMinutes(-20),
            Category = NotificationCategories.RainWindowsOpen,
            VehicleId = DemoVehicleRepository.DemoVehicle.Id,
        });
        await db.SaveChangesAsync(ct);
    }

    // The frost warning the ZS had last evening, parked at home with a cold night ahead
    // (DemoWeatherClient) and its weekday routine from home (DemoDepartureSource).
    private static async Task SeedFrostWarningAsync(AppDbContext db, CancellationToken ct)
    {
        db.AppNotifications.Add(new AppNotification
        {
            Title = "Frost before you leave",
            Body = "Down to -3 °C before the car usually leaves at 07:40. Front defrost can start 15 minutes before.",
            CreatedAt = DateTime.UtcNow.Date.AddDays(-1).AddHours(18).AddMinutes(30),
            Category = NotificationCategories.FrostWarning,
            VehicleId = DemoVehicleRepository.DemoVehicle.Id,
        });
        await db.SaveChangesAsync(ct);
    }

    // The reminder the ZS sent three evenings ago, left at home at 38 % without the cable in.
    private static async Task SeedPlugInReminderAsync(AppDbContext db, CancellationToken ct)
    {
        db.AppNotifications.Add(new AppNotification
        {
            Title = "Not plugged in at home",
            Body = "The battery is at 38% and the charger is not connected.",
            CreatedAt = DateTime.UtcNow.Date.AddDays(-3).AddHours(18).AddMinutes(45),
            Category = NotificationCategories.NotPluggedIn,
            VehicleId = DemoVehicleRepository.DemoVehicle.Id,
        });
        await db.SaveChangesAsync(ct);
    }

    // The ZS still has its summer tyres on, and the demo's winter week (DemoWeatherClient) asked
    // for winter tyres yesterday morning: the reminder is in the bell, its button not yet pressed.
    private static async Task SeedTyresAsync(AppDbContext db, bool weatherEnabled, CancellationToken ct)
    {
        db.VehicleTyres.Add(new VehicleTyres { VehicleId = DemoVehicleRepository.DemoVehicle.Id, Fitted = TyreSet.Summer });
        if (weatherEnabled)
        {
            db.AppNotifications.Add(new AppNotification
            {
                Title = "Time for winter tyres",
                Body = "Every day of the coming week averages below 7 °C, 3 °C at the warmest: too cold for summer tyres.",
                CreatedAt = DateTime.UtcNow.Date.AddDays(-1).AddHours(8),
                Category = NotificationCategories.TyreSeasonFor(TyreSet.Winter),
                VehicleId = DemoVehicleRepository.DemoVehicle.Id,
            });
        }
        await db.SaveChangesAsync(ct);
    }

    // The ZS was taken out four days ago while Sam's and Robin's phones both reported from home,
    // as a valet or a borrower would: the push phone fusion sent once the trip's phones were read.
    private static async Task SeedUnknownDriverAsync(AppDbContext db, CancellationToken ct)
    {
        db.AppNotifications.Add(new AppNotification
        {
            Title = "Driven without a known phone",
            Body = "The trip that started at 14:10 had none of your drivers' phones on board; they reported from elsewhere.",
            CreatedAt = DateTime.UtcNow.Date.AddDays(-4).AddHours(13).AddMinutes(55),
            Category = NotificationCategories.UnknownDriver,
            VehicleId = DemoVehicleRepository.DemoVehicle.Id,
        });
        await db.SaveChangesAsync(ct);
    }

    // The warning the ZS sent on a recent evening before a weekday, the days it leaves home
    // (DemoDepartureSource): at 31 %, short of what that weekday's drives usually use.
    private static async Task SeedChargeForDepartureAsync(AppDbContext db, CancellationToken ct)
    {
        var sent = DateTime.UtcNow.Date.AddDays(-2).AddHours(19);
        while (sent.AddDays(1).DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            sent = sent.AddDays(-1);
        var day = CultureInfo.InvariantCulture.DateTimeFormat.GetDayName(sent.AddDays(1).DayOfWeek);
        db.AppNotifications.Add(new AppNotification
        {
            Title = "Charge before you leave",
            Body = $"Your {day} drives usually use about 34% and the battery is at 31%. The car usually leaves at 07:40; plug it in before then.",
            CreatedAt = sent,
            Category = NotificationCategories.ChargeForDeparture,
            VehicleId = DemoVehicleRepository.DemoVehicle.Id,
        });
        await db.SaveChangesAsync(ct);
    }

    // The ZS locks itself when left unlocked, and did so last night: nothing runs it in demo mode
    // (there is no Worker), so the last lock is what the settings show, with the push it sent.
    private static async Task SeedAutoLockAsync(AppDbContext db, CancellationToken ct)
    {
        var lockedAt = DateTime.UtcNow.AddHours(-14);
        db.AutoLockRules.Add(new AutoLockRule
        {
            VehicleId = DemoVehicleRepository.DemoVehicle.Id,
            Enabled = true,
            UsePhone = true,
            HandledParkedAt = lockedAt.AddMinutes(-8),
            LastRunAt = lockedAt,
            LastOutcome = AutoLockOutcome.Locked,
            LastTrigger = AutoLockTrigger.Polls,
        });
        db.AppNotifications.Add(new AppNotification
        {
            Title = "Car Locked Automatically",
            Body = "Your car was left unlocked, so GarageStack locked it",
            CreatedAt = lockedAt,
            Category = NotificationCategories.AutoLocked,
            VehicleId = DemoVehicleRepository.DemoVehicle.Id,
        });
        await db.SaveChangesAsync(ct);
    }
}
