using System.Globalization;
using GarageStack.Core.Configuration;
using GarageStack.Core.Interfaces;
using GarageStack.Data.Extensions;
using GarageStack.Worker.Mqtt;
using GarageStack.Worker.Services;
using Serilog;

Log.Logger = HostingExtensions.CreateBootstrapLogger();

try
{
    var builder = Host.CreateApplicationBuilder(args);
    builder.Configuration.AddGarageStackEnvironment();

    // What the rest of startup logs follows the configured levels from here on.
    Log.Logger = HostingExtensions.CreateBootstrapLogger(builder.Configuration);
    builder.Services.AddGarageStackSerilog(builder.Configuration, "worker");

    var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("DefaultConnection is not configured.");

    // Push notification titles and bodies come from Resources/NotificationStrings*.resx. The
    // Worker has no browser request to take a language from, so the language is a deployment
    // setting (NOTIFICATION_LANGUAGE, English unless it says otherwise). Only the UI culture is
    // changed: number and date parsing of gateway payloads stays culture-invariant.
    ApplyNotificationCulture(builder.Configuration.TextOrDefault("Notifications:Culture", "en"));
    builder.Services.AddLocalization(opts => opts.ResourcesPath = "Resources");

    builder.Services.AddGarageStackData(connectionString);
    builder.Services.Configure<MqttOptions>(builder.Configuration.GetSection(MqttOptions.SectionName));
    builder.Services.AddVehicleDefaults(builder.Configuration);
    builder.Services.AddSingleton(VapidOptions.From(builder.Configuration));
    // Every notification goes to the bell, and from there to each channel that is set up.
    builder.Services.AddSingleton<IPushSender, PushSenderService>();
    builder.Services.AddSingleton<INotificationChannel, WebPushChannel>();
    builder.Services.AddSingleton<WebhookChannel>();
    builder.Services.AddSingleton<INotificationChannel>(sp => sp.GetRequiredService<WebhookChannel>());
    builder.Services.AddHostedService(sp => sp.GetRequiredService<WebhookChannel>());
    builder.Services.AddSingleton<MqttConnectionState>();
    builder.Services.AddSingleton<GatewaySignInState>();
    builder.Services.AddSingleton<PhoneFusionState>();
    builder.Services.AddHostedService<MqttConsumerService>();
    builder.Services.AddHostedService<WorkerHeartbeatService>();
    builder.Services.AddSingleton<ParkedDepartures>();
    builder.Services.AddHostedService<PushNotificationCheckService>();
    builder.Services.AddHostedService<MaintenanceCheckService>();
    builder.Services.AddHostedService<ReminderService>();
    builder.Services.AddHostedService<TyreTrendCheckService>();
    builder.Services.AddHostedService<DrivingSummaryService>();
    builder.Services.AddHostedService<PoiPreCachingService>();
    builder.Services.AddHostedService<TripRecorderService>();
    builder.Services.AddScoped<UnknownDriverAlert>();
    builder.Services.AddHostedService<PhoneFusionService>();
    // The Dutch registration's APK, recalls and insurance; stops at once unless RDW_ENABLED is set.
    builder.Services.AddHostedService<RdwSyncService>();
    // Rain on a car parked with a window open; stops at once unless WEATHER_ENABLED is set.
    builder.Services.AddHostedService<WeatherAlertService>();

    // Climate schedules: the Worker decides when, the Api sends the commands (see VehicleCommandClient).
    builder.Services.AddSingleton(TimeProvider.System);
    builder.Services.AddSingleton<CommandAnswerWaiter>();
    builder.Services.AddSingleton<IVehicleCommandClient, VehicleCommandClient>();
    builder.Services.AddSingleton<ClimateScheduleConditionReader>();
    builder.Services.AddSingleton<ClimateScheduleRunner>();
    builder.Services.AddSingleton<ClimateScheduleAnnouncer>();
    builder.Services.AddHostedService<ClimateScheduleService>();
    // Climate kept on past the car's own 10 minutes, started again by the Worker as each runs out.
    builder.Services.AddHostedService<ClimateRunService>();
    // Walk-away locking: a car parked and left unlocked is locked by the Worker, through the Api.
    builder.Services.AddSingleton<AutoLockRunner>();
    builder.Services.AddHostedService<AutoLockService>();

    var retention = TelemetryRetentionOptions.From(builder.Configuration);
    if (retention.FullDetailDays is { } fullDetailDays)
        Log.Information("Telemetry keeps full detail for {Days} days, then is compacted into quarter-hour rows", fullDetailDays);
    else
        Log.Information("Telemetry compaction is off; every row is kept");
    builder.Services.AddSingleton(retention);
    builder.Services.AddHostedService<HousekeepingService>();

    var host = builder.Build();

    host.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "Worker terminated unexpectedly");
    Environment.ExitCode = 1;
}
finally
{
    Log.CloseAndFlush();
}

static void ApplyNotificationCulture(string cultureName)
{
    try
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Log.Information("Notification language: {Culture}", culture.Name);
    }
    catch (CultureNotFoundException)
    {
        Log.Warning("NOTIFICATION_LANGUAGE '{Culture}' is not a known culture; notifications stay in English", cultureName);
    }
}
