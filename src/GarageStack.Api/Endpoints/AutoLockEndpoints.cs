using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Api.Endpoints;

/// <summary>
/// A vehicle's walk-away locking. The API only keeps the rule; the Worker locks the car
/// (AutoLockService) and records here how the last lock went.
/// </summary>
public static class AutoLockEndpoints
{
    public static IEndpointRouteBuilder MapAutoLockEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/vehicles/{vin}/auto-lock")
            .WithTags("Walk-away locking")
            .RequireAuthorization()
            .ResolvesVehicle();

        group.MapGet("/", async (HttpContext httpContext, IAutoLockRuleRepository rules, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            return Results.Ok(ToDto(await rules.GetAsync(vehicle.Id, ct)));
        })
        .Produces<AutoLockDto>()
        .WithSummary("Whether the car is locked when left unlocked, how, and how the last lock went");

        group.MapPut("/", async (
            HttpContext httpContext, AutoLockRequest req, IAutoLockRuleRepository rules, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            if (Validate(req) is { } error) return ApiProblems.BadRequest(error);

            var rule = await rules.SaveAsync(vehicle.Id, r =>
            {
                r.Enabled = req.Enabled;
                r.DelayMinutes = req.DelayMinutes;
                r.UsePhone = req.UsePhone;
                r.PhoneDistanceMeters = req.PhoneDistanceMeters;
            }, ct);
            return Results.Ok(ToDto(rule));
        })
        .Produces<AutoLockDto>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("Switch walk-away locking on or off and set when it locks");

        return app;
    }

    internal static ValidationError? Validate(AutoLockRequest req)
    {
        if (req.DelayMinutes is < AutoLockLimits.MinDelayMinutes or > AutoLockLimits.MaxDelayMinutes)
            return new("autoLock.delayOutOfRange",
                $"Delay must be {AutoLockLimits.MinDelayMinutes} to {AutoLockLimits.MaxDelayMinutes} minutes");
        if (req.PhoneDistanceMeters is < AutoLockLimits.MinPhoneDistanceMeters or > AutoLockLimits.MaxPhoneDistanceMeters)
            return new("autoLock.phoneDistanceOutOfRange",
                $"Phone distance must be {AutoLockLimits.MinPhoneDistanceMeters} to {AutoLockLimits.MaxPhoneDistanceMeters} metres");
        return null;
    }

    // A car never set up reads as switched off, with the defaults a first save starts from.
    internal static AutoLockDto ToDto(AutoLockRule? rule)
    {
        rule ??= new AutoLockRule();
        return new(rule.Enabled, rule.DelayMinutes, rule.UsePhone, rule.PhoneDistanceMeters,
            AsUtc(rule.LastRunAt), rule.LastOutcome, rule.LastTrigger, rule.LastDetail);
    }

    // Postgres hands timestamps back as UTC, the in-memory demo database without a kind; either
    // way they are UTC and must serialize with their Z.
    private static DateTime? AsUtc(DateTime? value) =>
        value is { } v ? DateTime.SpecifyKind(v, DateTimeKind.Utc) : null;
}

/// <summary>
/// Walk-away locking as the user sets it. DelayMinutes (0 to 60) is how long after parking it waits
/// at least; UsePhone also locks as soon as a phone seen at the car is PhoneDistanceMeters (50 to
/// 1000) away from it.
/// </summary>
public record AutoLockRequest(bool Enabled, int DelayMinutes, bool UsePhone, int PhoneDistanceMeters);

/// <summary>The rule, with how the last lock went: when, what made it lock, and the car's answer.</summary>
public record AutoLockDto(
    bool Enabled, int DelayMinutes, bool UsePhone, int PhoneDistanceMeters,
    DateTime? LastRunAt, AutoLockOutcome? LastOutcome, AutoLockTrigger? LastTrigger, string? LastDetail);
