using System.Globalization;
using System.Text.Json.Serialization;
using GarageStack.Api;
using GarageStack.Api.Authentication;
using GarageStack.Api.Endpoints;
using GarageStack.Api.Hosting;
using GarageStack.Api.Hubs;
using GarageStack.Api.Mcp;
using GarageStack.Api.Reference;
using GarageStack.Api.Services;
using GarageStack.Core.Configuration;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Data;
using GarageStack.Data.Demo;
using GarageStack.Data.Extensions;
using GarageStack.Data.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Serilog;

Log.Logger = HostingExtensions.CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // User secrets are loaded automatically in Development; also load them in Demo so local
    // dev secrets (e.g. OpenChargeMap:ApiKey) are available when running start-demo.ps1.
    if (builder.Environment.IsEnvironment("Demo"))
        builder.Configuration.AddUserSecrets<Program>(optional: true);

    builder.Configuration.AddGarageStackEnvironment();

    // What the rest of startup logs follows the configured levels from here on.
    Log.Logger = HostingExtensions.CreateBootstrapLogger(builder.Configuration);
    builder.Services.AddGarageStackSerilog(builder.Configuration, "api");

    // Pin the key ring to a fixed, CWD-relative path (mirrors "logs/api-.log" above) instead of
    // relying on ASP.NET Core's implicit default, which resolves against the OS user profile.
    // A container running as a non-root user with no profile falls back to an in-memory key
    // ring there, silently invalidating every auth cookie on each restart.
    builder.Services.AddDataProtection()
        .PersistKeysToFileSystem(new DirectoryInfo("keys"));

    var isDemoMode = builder.Configuration.GetValue<bool>("DEMO_MODE");
    var apiReference = ApiReferenceOptions.From(builder.Configuration, builder.Environment.EnvironmentName, isDemoMode);

    builder.Services.AddLocalization(opts => opts.ResourcesPath = "Resources");
    builder.Services.Configure<MqttOptions>(builder.Configuration.GetSection(MqttOptions.SectionName));

    if (isDemoMode)
    {
        Log.Information("DEMO MODE enabled -- using in-memory fake data, no database or MQTT required");
        builder.Services.AddDemoServices();
        // Demo mode runs no Worker, so the log viewer reads a day of sample Worker entries instead.
        if (string.IsNullOrEmpty(builder.Configuration["LogFiles:WorkerDirectory"]))
            builder.Configuration["LogFiles:WorkerDirectory"] = DemoWorkerLog.Directory;
        // Demo mode's gateway carries commands out on the demo car and answers them.
        builder.Services.AddSingleton<IMqttPublisher>(sp => ActivatorUtilities.CreateInstance<DemoCommandPublisher>(
            sp, (DemoTelemetryRepository)sp.GetRequiredService<ITelemetryRepository>()));
        // Its releases are samples (DemoReleaseSource), so the version they are compared with is too.
        builder.Services.AddSingleton(new UpdateCheckOptions(
            builder.Configuration.SwitchOrDefault("UpdateCheck:Enabled", true), DemoReleaseSource.Installed));
        // Without a Worker, climate runs are kept going here.
        builder.Services.AddHostedService(sp => ActivatorUtilities.CreateInstance<DemoClimateRunClock>(
            sp, (DemoTelemetryRepository)sp.GetRequiredService<ITelemetryRepository>()));
    }
    else
    {
        var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection is not configured.");
        builder.Services.AddGarageStackData(connectionString);
        builder.Services.AddSingleton<MqttPublisher>();
        builder.Services.AddSingleton<IMqttPublisher>(sp => sp.GetRequiredService<MqttPublisher>());
        builder.Services.AddHostedService(sp => sp.GetRequiredService<MqttPublisher>());
        builder.Services.AddSingleton<VehicleCommandRequestHandler>();
        builder.Services.AddHostedService<TelemetryNotificationService>();
        builder.Services.AddHostedService<HomeAssistantPublisher>();
        // The gateway's refresh periods, when the configuration sets any (GATEWAY_REFRESH_*).
        builder.Services.AddSingleton<IRetainedMqttPublisher>(sp => sp.GetRequiredService<MqttPublisher>());
        builder.Services.AddSingleton(GatewayRefreshOptions.From(builder.Configuration));
        builder.Services.AddHostedService<GatewayRefreshPublisher>();
    }
    var releaseVersion = ReleaseVersion.Of(typeof(ApiEntryPoint).Assembly);
    builder.Services.AddGarageStackOpenApi(releaseVersion);
    builder.Services.AddGarageStackMcp(releaseVersion);
    builder.Services.AddSingleton(apiReference);
    builder.Services.AddSingleton(ApiTokenOptions.From(builder.Configuration, isDemoMode));
    // Every error answer is a ProblemDetails body; refusals add a `code` the browser translates.
    builder.Services.AddProblemDetails();
    builder.Services.ConfigureHttpJsonOptions(opts =>
    {
        opts.SerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles;
        opts.SerializerOptions.Converters.Add(new FiniteDoubleConverter());
    });

    builder.Services.AddVehicleDefaults(builder.Configuration);
    builder.Services.AddSingleton(VapidOptions.From(builder.Configuration));

    builder.Services.AddScoped<ChargingStationService>();
    builder.Services.AddScoped<PoiService>();
    builder.Services.AddScoped<GeocodeService>();
    builder.Services.AddScoped<TripPlaceService>();
    builder.Services.AddScoped<MapMatchService>();
    builder.Services.AddScoped<DataExport>();
    builder.Services.AddScoped<DiagnosticsExport>();
    builder.Services.AddSingleton(sp => LogDirectories.From(sp.GetRequiredService<IConfiguration>()));
    builder.Services.AddSingleton(sp => DiagnosticsFeatures.From(sp, isDemoMode));
    builder.Services.AddScoped<VehicleFactsService>();
    builder.Services.AddSingleton<VehicleCommandGate>();
    builder.Services.AddSingleton<VehicleCommandSender>();
    builder.Services.AddSingleton<ClimateRunBroadcaster>();
    builder.Services.AddSingleton<GatewaySignInMonitor>();
    builder.Services.AddSingleton<PhoneFusionMonitor>();

    builder.Services.AddSignalR();
    builder.Services.AddSingleton<VehicleFollowers>();
    builder.Services.AddGarageStackHealthChecks(isDemoMode);

    // Asks GitHub once a day for the releases, for the menu's update notice and its dialog.
    builder.Services.AddHttpClient(GitHubReleaseClient.HttpClientName, client =>
    {
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UpstreamHttp.UserAgent);
        client.Timeout = TimeSpan.FromSeconds(15);
    });
    // Demo mode has registered both of these already.
    builder.Services.TryAddSingleton(new UpdateCheckOptions(
        builder.Configuration.SwitchOrDefault("UpdateCheck:Enabled", true),
        releaseVersion,
        ZipExport.AppVersion?.Split('+')[0]));
    builder.Services.TryAddSingleton<IReleaseSource, GitHubReleaseClient>();
    builder.Services.AddSingleton<UpdateCheckService>();
    builder.Services.AddHostedService(sp => sp.GetRequiredService<UpdateCheckService>());

    builder.Services.AddGarageStackAuthentication(builder.Configuration, builder.Environment);
    builder.Services.AddGarageStackRateLimiting(builder.Configuration);

    // The browser origins allowed to call the API: CORS for cross-origin deployments and the
    // CSRF origin check below. Read once here; it is fixed for the process lifetime.
    var allowedOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [];
    builder.Services.AddGarageStackCors(allowedOrigins, builder.Environment);

    var app = builder.Build();

    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (isDemoMode)
        {
            var demo = scope.ServiceProvider.GetRequiredService<DemoOptions>();
            await DemoSeeder.SeedAsync(db, scope.ServiceProvider.GetRequiredService<RdwOptions>().Enabled, demo,
                weatherEnabled: scope.ServiceProvider.GetRequiredService<WeatherOptions>().Enabled);
            await DemoSeeder.LabelTripsAsync(
                demo.Vehicles,
                scope.ServiceProvider.GetRequiredService<ICommutePlaceRepository>(),
                scope.ServiceProvider.GetRequiredService<IVehicleDriverRepository>(),
                scope.ServiceProvider.GetRequiredService<ITripRepository>());
        }
        else
        {
            await DatabaseStartup.RunWhenReadyAsync(
                db.Database.MigrateAsync, app.Logger, app.Services.GetRequiredService<TimeProvider>());
            await app.Services.GetRequiredService<VapidKeys>().EnsureAsync(CancellationToken.None);
        }
    }

    app.UseExceptionHandler();
    app.UseGarageStackForwardedHeaders();
    app.UseGarageStackRequestLogging();
    app.UseCors();

    // Rate limiting runs before the CSRF origin check so that a flood of requests with a
    // spoofed/mismatched Origin gets throttled instead of generating unbounded warning-log
    // volume in the check.
    app.UseRateLimiter();
    app.UseCsrfOriginCheck(allowedOrigins);

    app.UseRequestLocalization(new RequestLocalizationOptions
    {
        DefaultRequestCulture = new RequestCulture("en"),
        SupportedCultures = SupportedCultures(),
        SupportedUICultures = SupportedCultures(),
    });
    app.UseAuthentication();
    app.UseApiReferencePage(apiReference);
    app.UseMiddleware<ApiTokenAuthentication.ReadOnlyMiddleware>();
    app.UseAuthorization();

    // The OpenAPI document and the reference page that shows it, for whoever is signed in: a
    // token reads the document, a browser opens the page on the app's own address. The page only
    // where API_REFERENCE_ENABLED (or demo mode, or development) switches it on.
    app.MapApiReferencePage(apiReference);

    app.MapHealthEndpoints();
    app.MapHub<TelemetryHub>("/hubs/telemetry").RequireAuthorization();
    app.MapAuthEndpoints();
    app.MapSettingsEndpoints();
    app.MapApiTokenEndpoints();
    app.MapWebhookEndpoints();
    app.MapCalendarEndpoints();
    app.MapExportEndpoints();
    app.MapDiagnosticsEndpoints();
    app.MapLogEndpoints();
    app.MapVehicleEndpoints();
    app.MapTripEndpoints();
    app.MapPushEndpoints();
    app.MapNotificationEndpoints();
    app.MapMaintenanceEndpoints();
    app.MapReminderEndpoints();
    app.MapClimateScheduleEndpoints();
    app.MapClimateRunEndpoints();
    app.MapAutoLockEndpoints();
    app.MapCommutePlaceEndpoints();
    app.MapVehicleDriverEndpoints();
    app.MapVehicleTyresEndpoints();
    app.MapLiveTripEndpoints();
    app.MapFavouriteRouteEndpoints();
    app.MapVisitedPlaceEndpoints();
    app.MapFeatureEndpoints();
    app.MapRdwEndpoints();
    app.MapDawarichEndpoints();
    app.MapPhonePositionEndpoints();
    app.MapWidgetEndpoints();
    app.MapUpdateEndpoints();
    app.MapWeatherEndpoints();
    app.MapGatewayEndpoints();
    app.MapClientErrorEndpoints();
    app.MapMapEndpoints();
    app.MapGarageStackMcp();

    if (isDemoMode)
    {
        var demoTelemetry = app.Services.GetRequiredService<ITelemetryRepository>();
        app.MapDemoEndpoints(demoTelemetry);
    }

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "API terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}

// The languages a request can ask for (Accept-Language, or ?culture= on the calendar feed). Plain
// "pt" is Brazilian Portuguese, held in Resources/*.pt.resx; a pt-BR request falls back to it.
// pt-PT has files of its own.
static List<CultureInfo> SupportedCultures() =>
    [.. new[] { "en", "nl", "es", "fr", "pt", "pt-PT" }.Select(CultureInfo.GetCultureInfo)];
