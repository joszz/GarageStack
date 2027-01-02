using System.Text.Json;
using System.Text.Json.Nodes;
using GarageStack.Api.Authentication;
using GarageStack.Api.Reference;
using GarageStack.Api.Services;
using GarageStack.Core.Configuration;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.OpenApi;
using Scalar.AspNetCore;

namespace GarageStack.Api.Endpoints;

public static class VehicleEndpoints
{
    // What the tyre history dialog charts.
    internal const int TyreHistoryDays = 30;

    /// <summary>The days the daily statistics cover when no period is asked for.</summary>
    internal const int DefaultStatisticsDays = 30;

    /// <summary>The most days the daily statistics read at once.</summary>
    internal static readonly int LongestStatisticsDays = (int)DateRange.LongestStatisticsSpan.TotalDays;

    internal static readonly ValidationError UnknownTimeZone =
        new("stats.timeZoneUnknown", "timeZone must be an IANA time zone, such as Europe/Amsterdam");

    /// <summary>Held to for a command sent with an API token; one from a session has the global limit only.</summary>
    internal const string CommandRateLimitPolicy = "token-commands";

    /// <summary>The log category of the line each command sent from the app writes.</summary>
    internal const string CommandLogCategory = "GarageStack.Commands";

    public static IEndpointRouteBuilder MapVehicleEndpoints(this IEndpointRouteBuilder app)
    {
        // Every command says who sent it: with several accounts, or an SSO group that takes in
        // more people than meant to, the log is where an unlock nobody owns up to is traced.
        var commandLog = app.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(CommandLogCategory);

        var group = app.MapGroup("/api/vehicles")
            .WithTags("Vehicles")
            .RequireAuthorization();

        // Resolved once here rather than taken as a handler parameter: it is deployment
        // configuration, not request input.
        var defaults = app.ServiceProvider.GetRequiredService<VehicleDefaults>();
        var clock = app.ServiceProvider.GetRequiredService<TimeProvider>();

        group.MapGet("/", async (IVehicleRepository vehicles, CancellationToken ct) =>
        {
            var all = await vehicles.GetAllAsync(ct);
            return Results.Ok(all.Select(v => VehicleListItemDto.From(v, defaults)));
        })
        .Produces<VehicleListItemDto[]>()
        .WithSummary("List all vehicles");

        // The deployment's own thresholds: what a car with no settings of its own gets. A car's
        // own are under /{vin}/tyre-pressure-thresholds.
        group.MapGet("/tyre-pressure-thresholds", () => Results.Ok(defaults.Tyres))
        .Produces<TyrePressureThresholds>()
        .WithSummary("Get the deployment's tyre pressure colour-coding thresholds, which a vehicle without settings of its own uses");

        var vehicleGroup = group.MapGroup("/{vin}").ResolvesVehicle();

        vehicleGroup.MapGet("/tyre-pressure-thresholds", (HttpContext httpContext) =>
            Results.Ok(VehicleSettingsResolver.Resolve(httpContext.ResolvedVehicle(), defaults).Tyres))
        .Produces<TyrePressureThresholds>()
        .WithSummary("Get the vehicle's tyre pressure colour-coding thresholds: its own settings, else the deployment's");

        vehicleGroup.MapVehicleSettings(defaults);

        vehicleGroup.MapGet("/config", (HttpContext httpContext) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            if (vehicle.ConfigJson is null) return Results.Ok(new Dictionary<string, string>());
            var config = SafeJson.TryDeserialize<Dictionary<string, string>>(vehicle.ConfigJson)
                ?? new Dictionary<string, string>();
            return Results.Ok(config);
        })
        .Produces<Dictionary<string, string>>()
        .WithSummary("Get vehicle capability config");

        MapEquipmentSetting(vehicleGroup, "/power-tailgate", Equipment.PowerTailgate,
            "Say whether the vehicle has a power tailgate, which the tailgate open and close commands need");
        MapEquipmentSetting(vehicleGroup, "/steering-wheel-heating", Equipment.SteeringWheelHeating,
            "Say whether the vehicle's steering wheel heating can be switched remotely, which the steering-wheel-heating command needs. Without it the status leaves steeringWheelHeating null");
        MapEquipmentSetting(vehicleGroup, "/sunroof", Equipment.Sunroof,
            "Say whether the vehicle has a sunroof. Without one the status leaves sunRoofOpen null, and the car is drawn without it");

        vehicleGroup.MapGet("/status", async (HttpContext httpContext, ITelemetryRepository telemetry, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            var snapshot = await telemetry.GetCurrentStateAsync(vehicle.Id, ct);
            return snapshot is null
                ? Results.NoContent()
                : Results.Ok(VehicleEquipment.WithoutMissingEquipment(snapshot, vehicle));
        })
        .Produces<TelemetrySnapshot>()
        .Produces(StatusCodes.Status204NoContent)
        .WithSummary("Get latest telemetry for a vehicle (204 before the car has reported anything). Doors and their windows the car's configuration codes say it lacks are null, and so is a sunroof the user or those codes say it lacks. A plug-in car (BEV or PHEV) that does not report its distance since the last charge gets it worked out from the odometer, once a charge has been recorded. A car that reports its rated electric range rather than a live one gets it worked out from the state of charge, with electricRangeEstimated set. batteryVoltageSustained is the 12V voltage to hold against a warning level: the highest of the last five minutes or more of readings, so one dip does not count");

        // A plain hybrid gets none: see ChargeSessionHistory.Applies.
        vehicleGroup.MapGet("/charge-sessions", async (
            HttpContext httpContext,
            ITelemetryRepository telemetry,
            DateTimeOffset? from,
            DateTimeOffset? to,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            var rangeError = DateRange.TryResolve(from, to, TimeSpan.FromDays(90), TimeSpan.FromDays(366),
                clock.GetUtcNow().UtcDateTime, out var start, out var end);
            if (rangeError is not null) return rangeError;
            if (!ChargeSessionHistory.Applies(VehicleSettingsResolver.Resolve(vehicle, defaults).VehicleType))
                return Results.Ok(Array.Empty<ChargeSession>());

            return Results.Ok(await telemetry.GetChargeSessionsAsync(vehicle.Id, start, end, ct));
        })
        .Produces<ChargeSession[]>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("Get the charge sessions in a period (default the last 90 days, at most 366), rebuilt from recorded charging-state transitions, and a charge no reading caught from the car's own last start and end times, without their power curves. A finished one that left the battery no fuller (climate run on the plug) is left out");

        // One session's power curve, read when someone opens it rather than for every session.
        vehicleGroup.MapGet("/charge-sessions/power", async (
            HttpContext httpContext,
            ITelemetryRepository telemetry,
            DateTimeOffset? from,
            DateTimeOffset? to,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            if (from is not { } fromValue)
                return ApiProblems.BadRequest("range.fromRequired", "from is required: the session's start");

            // Anchored on the start, so an old session's curve is cut at its far end, not its beginning.
            var start = fromValue.UtcDateTime;
            var end = to?.UtcDateTime ?? clock.GetUtcNow().UtcDateTime;
            if (start >= end)
                return ApiProblems.BadRequest("range.inverted", "from must be before to");
            if (end - start > ChargeSessionHistory.LongestPowerSpan)
                end = start + ChargeSessionHistory.LongestPowerSpan;
            if (!ChargeSessionHistory.Applies(VehicleSettingsResolver.Resolve(vehicle, defaults).VehicleType))
                return Results.Ok(Array.Empty<ChargeSessionPowerPoint>());

            return Results.Ok(await telemetry.GetChargePowerAsync(vehicle.Id, start, end, ct));
        })
        .Produces<ChargeSessionPowerPoint[]>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("Get the charging power recorded in one session, from its start to its end (or now), in kW");

        vehicleGroup.MapGet("/stats/daily", async (
            HttpContext httpContext,
            ITelemetryRepository telemetry,
            DateOnly? from,
            DateOnly? to,
            string? timeZone,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            // Days are the browser's: a day's total is from its local midnight to the next. A
            // browser that does not say its zone gets UTC days.
            if (!DateRange.TryFindZone(timeZone, TimeZoneInfo.Utc, out var zone))
                return ApiProblems.BadRequest(UnknownTimeZone);

            var today = ZoneTime.DateOf(clock.GetUtcNow().UtcDateTime, zone);
            if (DateRange.TryResolveDays(from, to, today, DefaultStatisticsDays, LongestStatisticsDays, out var first, out var last) is { } rangeError)
                return ApiProblems.BadRequest(rangeError);

            return Results.Ok(await telemetry.GetDailyStatsAsync(vehicle.Id, first, last, zone, today, ct));
        })
        .Produces<DailyStat[]>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("Daily statistics for a vehicle: one row per local day, from every reading of it");

        // A month of each tyre's daily average, and how each moved against the other three over
        // the last two weeks: what the slow-puncture alert looks at, for the tyre history dialog.
        vehicleGroup.MapGet("/tyres", async (
            HttpContext httpContext,
            ITelemetryRepository telemetry,
            string? timeZone,
            CancellationToken ct) =>
        {
            if (!DateRange.TryFindZone(timeZone, TimeZoneInfo.Utc, out var zone))
                return ApiProblems.BadRequest(UnknownTimeZone);

            var today = ZoneTime.DateOf(clock.GetUtcNow().UtcDateTime, zone);
            return Results.Ok(await GetTyreHistoryAsync(httpContext.ResolvedVehicle(), telemetry, defaults, zone, today, ct));
        })
        .Produces<TyreHistoryDto>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("A month of daily tyre pressures, and each tyre's change against the others over the last two weeks");

        // The temperature history dialog's curve: the last two days, so tonight stands beside last night.
        vehicleGroup.MapGet("/temperatures", async (
            HttpContext httpContext,
            ITelemetryRepository telemetry,
            DateTimeOffset? from,
            DateTimeOffset? to,
            CancellationToken ct) =>
        {
            var rangeError = DateRange.TryResolve(from, to, TimeSpan.FromHours(48), TimeSpan.FromDays(7),
                clock.GetUtcNow().UtcDateTime, out var start, out var end);
            if (rangeError is not null) return rangeError;

            return Results.Ok(await telemetry.GetTemperaturesAsync(httpContext.ResolvedVehicle().Id, start, end, ct));
        })
        .Produces<TemperaturePoint[]>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("The temperature in and outside the car in a period (default the last 48 hours, at most 7 days), in °C: one point per half hour, the mean of what the car reported in it, null for one without readings. A 0 a parked car sent without measuring is left out");

        vehicleGroup.MapPost("/commands/{command}", async (
            HttpContext httpContext,
            string command,
            JsonElement body,
            VehicleCommandSender sender,
            IClimateRunRepository climateRuns,
            ClimateRunBroadcaster climateRunBroadcaster,
            TimeProvider clock,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            // Checked before the body, so a car whose account is not known yet answers 409 whatever
            // was sent. The sender checks it again for callers that skip this endpoint.
            if (vehicle.SaicUser is null)
                return ApiProblems.Problem(StatusCodes.Status409Conflict, VehicleCommandSender.AccountUnknownCode,
                    "SAIC username not yet known for this vehicle");

            if (body.ValueKind != JsonValueKind.Object || !body.TryGetProperty("value", out var valueEl))
                return ApiProblems.BadRequest("command.valueMissing", "Missing 'value' in request body");

            if (valueEl.ValueKind != JsonValueKind.String)
                return ApiProblems.BadRequest("command.valueNotText", "'value' must be a string");

            var value = valueEl.GetString();
            if (string.IsNullOrWhiteSpace(value))
                return ApiProblems.BadRequest("command.valueEmpty", "'value' must be a non-empty string");

            var byToken = ApiTokenAuthentication.IsToken(httpContext.User);
            if (byToken && VehicleCommands.TopicFor(command) is not null && VehicleCommands.OpensCar(command, value))
                return ApiProblems.Problem(StatusCodes.Status403Forbidden,
                    ApiTokenAuthentication.CannotOpen.Code, ApiTokenAuthentication.CannotOpen.Message);

            // The resolved vehicle, not the raw route value, so the topic always matches the row
            // the filter found.
            var outcome = await sender.SendAsync(vehicle, command, value, ct);
            if (outcome.Refusal is { } refusal)
                return ApiProblems.BadRequest(refusal);

            // The command name and value come from the request: kept to one line, so they cannot
            // forge a log entry of their own.
            commandLog.LogInformation("Command {Command}={Value} sent for VIN={Vin} by {User}",
                LogRedaction.OneLine(command), LogRedaction.OneLine(value), LogRedaction.Vin(vehicle.Vin),
                byToken
                    ? ApiTokenAuthentication.LogName(httpContext.User)
                    : LogRedaction.Account(SessionPrincipal.ResolveDisplayName(httpContext.User)));

            // Switched off here, climate is not to be started again by the run keeping it on.
            if (command == ClimateSchedulePlan.ClimateCommand && value == "off"
                && await ClimateRunEndpoints.StopAsync(vehicle.Id, climateRuns, clock, ct))
                await climateRunBroadcaster.ChangedAsync(vehicle.Id, ct);

            return Results.Ok(new VehicleCommandSent(outcome.Topic!, value));
        })
        .Produces<VehicleCommandSent>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .AddOpenApiOperationTransformer(async (operation, context, ct) =>
        {
            // The commands there are, from the one table that sends them.
            if (operation.Parameters?.FirstOrDefault(p => p.Name == "command") is OpenApiParameter parameter)
                parameter.Schema = new OpenApiSchema
                {
                    Type = JsonSchemaType.String,
                    Enum = [.. VehicleCommands.Names.Order(StringComparer.Ordinal).Select(name => (JsonNode)JsonValue.Create(name))],
                };

            // The body is read by hand, so a missing or wrong value gets a code of its own; this
            // says what it holds instead of "any JSON".
            if (operation.RequestBody?.Content?.TryGetValue("application/json", out var body) == true
                && body is OpenApiMediaType media)
                media.Schema = await context.GetOrCreateSchemaAsync(typeof(VehicleCommandRequest), cancellationToken: ct);
        })
        .RequireRateLimiting(CommandRateLimitPolicy)
        .WithMetadata(new ApiTokenAuthentication.TakesCommandTokens())
        .WithBadge(ApiReferenceText.SendsToCarBadge)
        .WithSummary("Send a command to the vehicle via MQTT; the car's answer arrives later over SignalR");

        vehicleGroup.MapGet("/stats", async (
            HttpContext httpContext,
            DateTimeOffset? from,
            DateTimeOffset? to,
            ITelemetryRepository telemetry,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();

            var rangeError = DateRange.TryResolve(from, to, TimeSpan.FromDays(30), DateRange.LongestStatisticsSpan, clock.GetUtcNow().UtcDateTime, out var start, out var end);
            if (rangeError is not null) return rangeError;

            var stats = await telemetry.GetAggregateStatsAsync(vehicle.Id, start, end, ct);
            return Results.Ok(stats);
        })
        .Produces<VehicleAggregateStats>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("Get aggregate statistics for a vehicle over a date range");

        return app;
    }

    // The user's say, which wins over the car's codes: few cars report whether they have it.
    private static void MapEquipmentSetting(RouteGroupBuilder vehicleGroup, string route, Equipment equipment, string summary) =>
        vehicleGroup.MapPut(route, async (
            HttpContext httpContext,
            EquipmentSetting req,
            IVehicleRepository vehicles,
            CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            await vehicles.SetEquipmentAsync(vehicle.Id, equipment, req.Enabled, ct);
            return Results.Ok(new EquipmentSetting(req.Enabled));
        })
        .Produces<EquipmentSetting>()
        .WithSummary(summary);

    /// <summary>
    /// A month of daily tyre pressures and each tyre's change against the others, with the
    /// positions losing air decided by the slow-puncture alert's own rule, so neither the dialog
    /// nor an MCP client ever says a tyre is losing air when no alert would, or the other way round.
    /// </summary>
    internal static async Task<TyreHistoryDto> GetTyreHistoryAsync(
        Vehicle vehicle, ITelemetryRepository telemetry, VehicleDefaults defaults, TimeZoneInfo zone, DateOnly today,
        CancellationToken ct)
    {
        var days = await telemetry.GetDailyStatsAsync(vehicle.Id, today.AddDays(-(TyreHistoryDays - 1)), today, zone, today, ct);
        var trendFrom = today.AddDays(-(TyreTrend.WindowDays - 1));
        var trend = TyreTrend.Measure(days.Where(d => d.Date >= trendFrom));
        var losing = trend?.Losing(VehicleSettingsResolver.Resolve(vehicle, defaults).Tyres.DropBar)
            .Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.ToString()))
            .ToList() ?? [];
        return new TyreHistoryDto(days, trend, TyreTrend.WindowDays, losing);
    }
}

/// <summary>
/// A vehicle as the list endpoint returns it. <c>VehicleType</c> is the drivetrain detected from
/// the vehicle's reported hardware version (hev, phev, bev, or unknown while nothing has reported
/// one), served here so every client reads the same answer instead of parsing it themselves.
/// <c>VehicleTypeOverride</c> is the type set in the vehicle's settings, null when the detected
/// one stands. <c>HvBatteryCapacityKwh</c> rides along for the same reason: it decides how a
/// client turns a state of charge into kWh. It is the car's own setting, else the deployment's,
/// and null when neither says.
/// <c>SupportsTargetSoc</c> says whether the car takes a charge target, by the gateway's own test.
/// <c>HasPowerTailgate</c> says whether the boot can be opened and closed: what the user set, else
/// what the car's codes report.
/// <c>Name</c> is what the user calls the car, null while it goes by its model.
/// <c>SeatHeatingMaxLevel</c> is the highest level the front seats' heating can be switched to
/// remotely: 3, 1 for a car that only switches it on and off, and 0 when it cannot be switched.
/// <c>HasSteeringWheelHeating</c> says whether the steering wheel heating can be switched remotely:
/// what the user set, else what the car's codes report.
/// <c>HasSunroof</c> says whether the car has a sunroof: what the user set, else what the car's
/// codes report.
/// <c>CanHeatBatteryNow</c> says whether the battery heating can be switched on now: false for a car
/// whose codes say it heats its battery only on a schedule.
/// </summary>
public record VehicleListItemDto(
    int Id,
    string Vin,
    string? Name,
    string? Model,
    string? Series,
    DateTime CreatedAt,
    string VehicleType,
    string? VehicleTypeOverride,
    double? HvBatteryCapacityKwh,
    double AuxBatteryLowVolt,
    bool SupportsTargetSoc,
    bool HasPowerTailgate,
    int SeatHeatingMaxLevel,
    bool HasSteeringWheelHeating,
    bool HasSunroof,
    bool CanHeatBatteryNow)
{
    public static VehicleListItemDto From(Vehicle vehicle, VehicleDefaults defaults)
    {
        var effective = VehicleSettingsResolver.Resolve(vehicle, defaults);
        return new VehicleListItemDto(
            vehicle.Id, vehicle.Vin, vehicle.Settings?.Name, vehicle.Model, vehicle.Series, vehicle.CreatedAt,
            effective.DetectedVehicleType,
            vehicle.Settings?.VehicleType, effective.HvBatteryCapacityKwh, effective.Alerts.AuxBatteryLowVolt,
            VehicleTypeHelper.SupportsTargetSoc(vehicle), VehicleEquipment.HasPowerTailgate(vehicle),
            VehicleEquipment.SeatHeatingMaxLevel(vehicle), VehicleEquipment.HasSteeringWheelHeating(vehicle),
            VehicleEquipment.HasSunroof(vehicle),
            VehicleEquipment.CanHeatBatteryNow(vehicle));
    }
}

/// <summary>Whether the vehicle has the equipment, as the user says: it wins over what the car's codes report.</summary>
public record EquipmentSetting(bool Enabled);

/// <summary>A command's value, always as text: "on", "True", "80", or a small JSON object for a schedule.</summary>
public record VehicleCommandRequest(string Value);

/// <summary>A command as it was published: the gateway topic it went out on, and its value.</summary>
public record VehicleCommandSent(string Topic, string Value);

/// <summary>
/// A month of daily statistics (the same rows as /stats/daily, for the same chart) and, when there
/// are readings enough, each tyre's change against the others over <paramref name="TrendDays"/>,
/// with the positions losing air (frontLeft, rearRight, ...) by the slow-puncture alert's rule.
/// </summary>
public sealed record TyreHistoryDto(IReadOnlyList<DailyStat> Days, TyreChanges? Trend, int TrendDays, IReadOnlyList<string> Losing);
