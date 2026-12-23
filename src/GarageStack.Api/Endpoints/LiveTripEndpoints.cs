using System.Security.Cryptography;
using GarageStack.Api.Authentication;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.AspNetCore.Authentication;

namespace GarageStack.Api.Endpoints;

/// <summary>
/// Live trip links: an address that shows one drive of a car on a map to anyone who has it, and
/// ends with the drive (<see cref="LiveTrip"/>). Made and stopped from a signed-in session; read
/// without one, by the token, which travels in a header so it never lands in an access log.
/// </summary>
public static class LiveTripEndpoints
{
    internal const string PublicPath = "/api/live";

    /// <summary>The header the public page sends the token in.</summary>
    internal const string TokenHeader = "X-Live-Token";

    /// <summary>The rate limit policy the public read is held to.</summary>
    internal const string RateLimitPolicy = "live";

    // How long an ended or expired link is kept, so its page can still say the drive ended.
    private static readonly TimeSpan KeepEnded = TimeSpan.FromDays(1);

    public static IEndpointRouteBuilder MapLiveTripEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(PublicPath, async (
                HttpContext httpContext,
                ILiveTripLinkRepository links,
                IVehicleRepository vehicles,
                ITelemetryRepository telemetry,
                ITripRepository trips,
                TimeProvider clock,
                CancellationToken ct) =>
            {
                // The address is the secret: no cache along the way keeps a copy.
                httpContext.Response.Headers.CacheControl = "no-store";
                var presented = httpContext.Request.Headers[TokenHeader].ToString();
                var link = presented.Length == 0
                    ? null
                    : await links.FindByHashAsync(ApiTokenAuthentication.Hash(presented), ct);
                var vehicle = link is null ? null : (await vehicles.GetAllAsync(ct)).FirstOrDefault(v => v.Id == link.VehicleId);
                if (link is null || vehicle is null)
                    return ApiProblems.Problem(StatusCodes.Status404NotFound, "live.unknown",
                        "This live trip link is unknown, or so old it was forgotten");

                var now = clock.GetUtcNow().UtcDateTime;
                var state = await telemetry.GetMergedLatestAsync(vehicle.Id, ct);
                var live = LiveTrip.StateOf(link, now, vehicle.LastParkedAt, state?.EngineRunning);
                if (live != LiveTripState.Driving)
                    return Results.Ok(new LiveTripDto(NameOf(live), link.ExpiresAt, null, []));

                // Only what this drive reported: a reading from before the car last parked is where it stood.
                var position = state is { Latitude: { } lat, Longitude: { } lon } && !(state.RecordedAt <= vehicle.LastParkedAt)
                    ? new LiveTripPosition(lat, lon, state.Speed, state.Heading, state.RecordedAt)
                    : null;
                var trip = await trips.GetLatestAsync(vehicle.Id, now, ct);
                var trail = trip is null || trip.StartedAt < vehicle.LastParkedAt
                    ? []
                    : LiveTrip.Trail(trip.Points, link).Select(p => new LiveTripPoint(p.Latitude, p.Longitude)).ToList();
                return Results.Ok(new LiveTripDto(NameOf(live), link.ExpiresAt, position, trail));
            })
            .WithTags("Live trip links")
            .RequireRateLimiting(RateLimitPolicy)
            .Produces<LiveTripDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary($"What a live trip link shows, read by its token in the {TokenHeader} header without signing in: waiting, the car's position and route while it drives, or ended");

        var group = app.MapGroup("/api/vehicles/{vin}/live-links")
            .WithTags("Live trip links")
            .RequireAuthorization()
            .ResolvesVehicle();

        group.MapGet("/", async (
            HttpContext httpContext, ILiveTripLinkRepository links, ITelemetryRepository telemetry, TimeProvider clock,
            CancellationToken ct) =>
            Results.Ok(await OpenAsync(httpContext.ResolvedVehicle(), links, telemetry, clock.GetUtcNow().UtcDateTime, ct)))
        .Produces<List<LiveTripLinkDto>>()
        .WithSummary("The car's live trip links that have not ended, without their tokens");

        group.MapPost("/", async (
            HttpContext httpContext, CreateLiveTripLinkRequest req, ILiveTripLinkRepository links, ITelemetryRepository telemetry,
            TimeProvider clock, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            if (req.Hours is < 1 or > LiveTripLink.MaxHours)
                return ApiProblems.BadRequest("live.hoursInvalid", $"hours must be 1 to {LiveTripLink.MaxHours}");
            var now = clock.GetUtcNow().UtcDateTime;
            if ((await OpenAsync(vehicle, links, telemetry, now, ct)).Count >= LiveTripLink.MaxOpenPerVehicle)
                return ApiProblems.Problem(StatusCodes.Status409Conflict, "live.tooMany",
                    $"A car has at most {LiveTripLink.MaxOpenPerVehicle} live trip links open; stop one first");

            var token = Base64UrlTextEncoder.Encode(RandomNumberGenerator.GetBytes(32));
            var saved = await links.AddAsync(new LiveTripLink
            {
                VehicleId = vehicle.Id,
                TokenHash = ApiTokenAuthentication.Hash(token),
                CreatedAt = now,
                ExpiresAt = now.AddHours(req.Hours),
            }, now - KeepEnded, ct);
            var engineRunning = (await telemetry.GetMergedLatestAsync(vehicle.Id, ct))?.EngineRunning;
            return Results.Ok(new CreatedLiveTripLinkDto(ToDto(saved, vehicle, now, engineRunning), token));
        })
        .Produces<CreatedLiveTripLinkDto>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .WithSummary("Make a live trip link for the drive under way, or else the next one, open for at most the hours given; the response is the only time its token is shown");

        group.MapDelete("/{id:int}", async (HttpContext httpContext, int id, ILiveTripLinkRepository links, TimeProvider clock, CancellationToken ct) =>
            await links.StopAsync(httpContext.ResolvedVehicle().Id, id, clock.GetUtcNow().UtcDateTime, ct)
                ? Results.NoContent()
                : Results.NotFound())
        .Produces(StatusCodes.Status204NoContent)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Stop a live trip link: its page shows nothing more");

        return app;
    }

    // The car's links that still show something, in the state their page is in.
    private static async Task<List<LiveTripLinkDto>> OpenAsync(
        Vehicle vehicle, ILiveTripLinkRepository links, ITelemetryRepository telemetry, DateTime now, CancellationToken ct)
    {
        var open = await links.ListOpenAsync(vehicle.Id, now, ct);
        if (open.Count == 0) return [];
        var engineRunning = (await telemetry.GetMergedLatestAsync(vehicle.Id, ct))?.EngineRunning;
        return [.. open.Select(l => ToDto(l, vehicle, now, engineRunning)).Where(l => l.State != NameOf(LiveTripState.Ended))];
    }

    private static LiveTripLinkDto ToDto(LiveTripLink link, Vehicle vehicle, DateTime now, bool? engineRunning) =>
        new(link.Id, link.CreatedAt, link.ExpiresAt, NameOf(LiveTrip.StateOf(link, now, vehicle.LastParkedAt, engineRunning)));

    private static string NameOf(LiveTripState state) => state switch
    {
        LiveTripState.Driving => "driving",
        LiveTripState.Ended => "ended",
        _ => "waiting",
    };
}

/// <summary>What a live trip link's page shows.</summary>
/// <param name="State">waiting (the drive has not started), driving, or ended.</param>
/// <param name="ExpiresAt">When the link stops showing anything, even if the drive goes on.</param>
/// <param name="Position">Where the car is, while it drives and has reported since setting off.</param>
/// <param name="Trail">The drive's route since the link was made, oldest first; empty unless driving.</param>
public record LiveTripDto(string State, DateTime ExpiresAt, LiveTripPosition? Position, IReadOnlyList<LiveTripPoint> Trail);

/// <summary>The car's newest position on a live trip link.</summary>
/// <param name="Latitude">Where it is, in degrees.</param>
/// <param name="Longitude">Where it is, in degrees.</param>
/// <param name="SpeedKmh">Its speed then, when the car said.</param>
/// <param name="Heading">Its heading then in degrees from north, when the car said.</param>
/// <param name="RecordedAt">When the car reported it.</param>
public record LiveTripPosition(double Latitude, double Longitude, double? SpeedKmh, double? Heading, DateTime RecordedAt);

/// <summary>One fix of a live trip's route.</summary>
public record LiveTripPoint(double Latitude, double Longitude);

/// <summary>A live trip link as its owner sees it.</summary>
/// <param name="Id">The link, for stopping it.</param>
/// <param name="CreatedAt">When it was made: the route it shows starts there.</param>
/// <param name="ExpiresAt">When it stops showing anything, even if the drive goes on.</param>
/// <param name="State">waiting or driving; a link that ended is not listed.</param>
public record LiveTripLinkDto(int Id, DateTime CreatedAt, DateTime ExpiresAt, string State);

/// <summary>A live trip link to make.</summary>
/// <param name="Hours">The most hours it stays open, 1 to 12, should the drive not end first.</param>
public record CreateLiveTripLinkRequest(int Hours);

/// <summary>A live trip link just made.</summary>
/// <param name="Link">What the owner sees of it from now on.</param>
/// <param name="Token">The token for its address, shown this once and never again.</param>
public record CreatedLiveTripLinkDto(LiveTripLinkDto Link, string Token);
