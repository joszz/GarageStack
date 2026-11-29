using System.Globalization;
using GarageStack.Core.Helpers;
using GarageStack.Core.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Serilog.Events;

namespace GarageStack.Core.Configuration;

/// <summary>
/// Startup wiring the API and the Worker share. Both are hosts over the same deployment: they
/// read the same environment, log the same way (console plus a rolling file, with DEBUG_LOGS
/// opening the taps) and colour tyre pressure by the same thresholds.
/// </summary>
public static class HostingExtensions
{
    private const int DefaultRetainedLogFiles = 30;

    // A day's file that reaches this starts a second one rather than stopping the log for the rest
    // of the day (Serilog's default at 1 GB). Rolled files count towards the files kept.
    private const long MaxLogFileBytes = 100L * 1024 * 1024;

    /// <summary>
    /// Logger for the window before the host exists, so a failure while reading configuration
    /// still reaches the console instead of vanishing. Replaced by the configured logger as soon
    /// as the host is built. Without <paramref name="configuration"/> it logs from Information
    /// up; with it, it follows the same levels as the host's logger, so what startup reports
    /// (demo mode, the CORS and proxy warnings) heeds Serilog:MinimumLevel and DEBUG_LOGS too.
    /// </summary>
    public static ILogger CreateBootstrapLogger(IConfiguration? configuration = null)
    {
        var config = new LoggerConfiguration().WriteTo.Console();

        if (configuration is not null)
            ApplyLevels(config, configuration);

        return config.CreateBootstrapLogger();
    }

    /// <summary>
    /// Logging as both services do it: console plus a daily rolling file, kept for
    /// LOG_RETAINED_FILES files (30 by default) and rolled early at 100 MB, with levels read from
    /// configuration and DEBUG_LOGS=true turning on debug output. The <c>logFilePrefix</c> names
    /// that file, so "api" writes logs/api-20260916.log.
    /// </summary>
    public static IServiceCollection AddGarageStackSerilog(
        this IServiceCollection services, IConfiguration configuration, string logFilePrefix)
    {
        var retainedFiles = Math.Max(1, configuration.IntegerOrDefault("LogFiles:Retained", DefaultRetainedLogFiles));

        return services.AddSerilog((_, config) =>
            ApplyLevels(config, configuration)
                .WriteTo.Console()
                .WriteTo.File(
                    new LogFileFormatter(),
                    $"logs/{logFilePrefix}-.log",
                    rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: retainedFiles,
                    fileSizeLimitBytes: MaxLogFileBytes,
                    rollOnFileSizeLimit: true));
    }

    // The Serilog section of the configuration, plus the levels the app sets itself.
    private static LoggerConfiguration ApplyLevels(LoggerConfiguration config, IConfiguration configuration)
    {
        config.ReadFrom.Configuration(configuration);

        if (string.Equals(configuration["DEBUG_LOGS"], "true", StringComparison.OrdinalIgnoreCase))
            config.MinimumLevel.Debug()
                  .MinimumLevel.Override("Microsoft", LogEventLevel.Information)
                  .MinimumLevel.Override("System", LogEventLevel.Warning);

        // ASP.NET's own "Request starting" line repeats the request log line with the path
        // unredacted (the VIN in full), so it stays quiet whatever the configuration says.
        return config.MinimumLevel.Override("Microsoft.AspNetCore.Hosting.Diagnostics", LogEventLevel.Warning);
    }

    /// <summary>
    /// Tyre pressure thresholds from configuration, falling back per value to the generic
    /// passenger-car defaults. The API colour-codes the dashboard with them and the Worker decides
    /// whether a pressure is worth a notification, so both need the same numbers.
    /// </summary>
    public static IServiceCollection AddTyrePressureThresholds(
        this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection("TyrePressure");
        var defaults = TyrePressureThresholds.Default;

        return services.AddSingleton(new TyrePressureThresholds(
            DoubleOrDefault(section, "LowBar", defaults.LowBar),
            DoubleOrDefault(section, "GoodBar", defaults.GoodBar),
            DoubleOrDefault(section, "HighBar", defaults.HighBar),
            DoubleOrDefault(section, "DropBar", defaults.DropBar)));
    }

    /// <summary>
    /// The levels the Worker's alerts fire at, from configuration, falling back per value to
    /// <see cref="AlertThresholds.Default"/>.
    /// </summary>
    public static IServiceCollection AddAlertThresholds(
        this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection("Alerts");
        var defaults = AlertThresholds.Default;

        return services.AddSingleton(new AlertThresholds(
            DoubleOrDefault(section, "AuxBatteryLowVolt", defaults.AuxBatteryLowVolt),
            DoubleOrDefault(section, "LowFuelPercent", defaults.LowFuelPercent),
            DoubleOrDefault(section, "LowEvPercent", defaults.LowEvPercent),
            DoubleOrDefault(section, "StaleDataHours", defaults.StaleDataHours)));
    }

    private static double DoubleOrDefault(IConfiguration section, string key, double fallback) =>
        double.TryParse(section[key], NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : fallback;

    /// <summary>
    /// How long a climate run lasts unless chosen otherwise: CLIMATE_RUN_MINUTES, taken only as a
    /// whole number of the car's 10-minute cycles from 10 to 40, so a value the climate controls
    /// cannot offer leaves the car's own 10 minutes.
    /// </summary>
    public static int ClimateRunMinutes(IConfiguration configuration)
    {
        var minutes = configuration.IntegerOrDefault("Climate:RunMinutes", ClimateRunLimits.MinMinutes);
        return ClimateRunLimits.IsValidMinutes(minutes) ? minutes : ClimateRunLimits.MinMinutes;
    }

    /// <summary>
    /// Every deployment default a car's own settings fall back to (tyres, alerts, battery size, climate run),
    /// registered one by one and together as <see cref="VehicleDefaults"/> for
    /// <see cref="Helpers.VehicleSettingsResolver"/>.
    /// </summary>
    public static IServiceCollection AddVehicleDefaults(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.AddTyrePressureThresholds(configuration);
        services.AddAlertThresholds(configuration);
        services.AddHvBatteryCapacity(configuration);
        var climateRunMinutes = ClimateRunMinutes(configuration);
        return services.AddSingleton(sp => new VehicleDefaults(
            sp.GetRequiredService<TyrePressureThresholds>(),
            sp.GetRequiredService<AlertThresholds>(),
            sp.GetRequiredService<HvBatteryCapacity>(),
            climateRunMinutes));
    }

    /// <summary>
    /// The traction battery's real capacity from configuration, or
    /// <see cref="HvBatteryCapacity.Unknown"/> when the deployment has not said. A value of zero
    /// or less is treated as unset: it would make every state of charge meaningless rather than
    /// merely unknown.
    /// </summary>
    public static IServiceCollection AddHvBatteryCapacity(
        this IServiceCollection services, IConfiguration configuration)
    {
        var configured = configuration["HvBattery:CapacityKwh"];
        var parsed = double.TryParse(configured, NumberStyles.Float, CultureInfo.InvariantCulture, out var kwh)
            && kwh > 0
                ? new HvBatteryCapacity(kwh)
                : HvBatteryCapacity.Unknown;

        return services.AddSingleton(parsed);
    }

    /// <summary>
    /// An integer setting, falling back to <paramref name="fallback"/> when it is unset, blank or
    /// unparseable. Deployments pass configuration through environment variables, where "unset"
    /// usually arrives as an empty string rather than as a missing key.
    /// </summary>
    public static int IntegerOrDefault(this IConfiguration configuration, string key, int fallback) =>
        int.TryParse(configuration[key], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : fallback;

    /// <summary>
    /// An on/off setting: "true" or "false" in any casing, <paramref name="fallback"/> for anything
    /// else. A switch that defaults to on therefore only goes off for an explicit "false".
    /// </summary>
    public static bool SwitchOrDefault(this IConfiguration configuration, string key, bool fallback) =>
        bool.TryParse(configuration[key], out var parsed) ? parsed : fallback;

    /// <summary>A text setting, falling back to <paramref name="fallback"/> when it is unset or blank.</summary>
    public static string TextOrDefault(this IConfiguration configuration, string key, string fallback) =>
        configuration[key] is { } value && !string.IsNullOrWhiteSpace(value) ? value : fallback;
}
