using GarageStack.Api.Services;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.AspNetCore.Mvc;

namespace GarageStack.Api.Endpoints;

/// <summary>
/// My world: the hexagons and towns a car has been in, the badges that earned it, and the album of
/// the trips worth remembering. Worked out from the saved trips when asked for.
/// </summary>
public static class WorldEndpoints
{
    public static IEndpointRouteBuilder MapWorldEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/vehicles/{vin}/world")
            .WithTags("My world")
            .RequireAuthorization()
            .ResolvesVehicle();
        // The clock, not request input.
        var clock = app.ServiceProvider.GetRequiredService<TimeProvider>();

        IResult? CheckZone(string? timeZone, out TimeZoneInfo zone) =>
            DateRange.TryFindZone(timeZone, clock.LocalTimeZone, out zone)
                ? null
                : ApiProblems.BadRequest("world.timeZoneUnknown", "timeZone must be a known IANA time zone, such as Europe/Amsterdam");

        group.MapGet("/", async (HttpContext httpContext, string? timeZone, WorldService world, CancellationToken ct) =>
            CheckZone(timeZone, out var zone) ?? Results.Ok(await world.GetAsync(httpContext.ResolvedVehicle(), zone, ct)))
        .Produces<WorldView>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("Get where the car has been: hexagons of about 1 km², towns, badges and collections. A long history is read a part at a time: ask again while tripsPending is above 0");

        group.MapGet("/trips/{tripId:long}", async (
            HttpContext httpContext, long tripId, string? timeZone, WorldService world, CancellationToken ct) =>
        {
            if (CheckZone(timeZone, out var zone) is { } refused) return refused;
            return await world.GetNewsAsync(httpContext.ResolvedVehicle(), tripId, zone, ct) is { } news
                ? Results.Ok(news)
                : Results.NotFound();
        })
        .Produces<WorldTripNews>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Get what one trip added: new hexagons, new towns and badges. 404 for a hidden trip, which counts nowhere");

        group.MapPost("/lookup", async (HttpContext httpContext, long? tripId, WorldService world, CancellationToken ct) =>
            Results.Ok(await world.LookUpAsync(httpContext.ResolvedVehicle(), tripId, ct)))
        .Produces<WorldLookup>()
        .WithSummary("Look up a few of the towns the car has been in that are not known yet, or only those of one trip. Each takes a second or more; ask again while pending is true and found above 0");

        group.MapPut("/towns/{townId:int}", async (
            HttpContext httpContext, int townId, WorldTownRequest req, IWorldRepository repository, WorldService world, CancellationToken ct) =>
        {
            if (req.Note?.Trim().Length > WorldLimits.NoteMaxLength)
                return ApiProblems.BadRequest("world.noteTooLong", $"note may not exceed {WorldLimits.NoteMaxLength} characters");
            if (await world.TownKeyAsync(townId, ct) is not { } key) return Results.NotFound();

            await repository.ChangeMarkAsync(httpContext.ResolvedVehicle().Id, key, mark =>
            {
                mark.Kind = req.Kind;
                mark.Note = Text(req.Note);
            }, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Say whether a town was a visit or only passed through, and note something about it. A null kind leaves it to how long the car stayed");

        group.MapPut("/towns/{townId:int}/photo", async (
            HttpContext httpContext, int townId, IWorldRepository repository, WorldService world, CancellationToken ct) =>
        {
            if (await world.TownKeyAsync(townId, ct) is not { } key) return Results.NotFound();
            return await SetPhotoAsync(httpContext, repository, clock, async (vehicleId, photoId) =>
            {
                int? before = null;
                await repository.ChangeMarkAsync(vehicleId, key, mark => (before, mark.PhotoId) = (mark.PhotoId, photoId), ct);
                return before;
            }, ct);
        })
        .AcceptsPhoto()
        .WithSummary("Put a photo with a town, in place of the one it has");

        group.MapDelete("/towns/{townId:int}/photo", async (
            HttpContext httpContext, int townId, IWorldRepository repository, WorldService world, CancellationToken ct) =>
        {
            if (await world.TownKeyAsync(townId, ct) is not { } key) return Results.NotFound();
            var vehicleId = httpContext.ResolvedVehicle().Id;
            int? before = null;
            await repository.ChangeMarkAsync(vehicleId, key, mark => (before, mark.PhotoId) = (mark.PhotoId, null), ct);
            if (before is { } id) await repository.DeletePhotoAsync(vehicleId, id, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Remove a town's photo");

        group.MapGet("/album", async (HttpContext httpContext, string? timeZone, WorldService world, CancellationToken ct) =>
            CheckZone(timeZone, out var zone) ?? Results.Ok(await world.GetAlbumAsync(httpContext.ResolvedVehicle(), zone, ct)))
        .Produces<WorldAlbum>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("Get the album: the trips worth remembering as stamps, the newest first, each with why it is there, and the styles the car's trips have earned. Starred trips are always in it");

        group.MapPut("/album/{tripId:long}", async (
            HttpContext httpContext, long tripId, WorldStampRequest req, ITripRepository trips, IWorldRepository repository,
            WorldService world, CancellationToken ct) =>
        {
            var vehicle = httpContext.ResolvedVehicle();
            if (req.Title?.Trim().Length > WorldLimits.TitleMaxLength)
                return ApiProblems.BadRequest("world.titleTooLong", $"title may not exceed {WorldLimits.TitleMaxLength} characters");
            if (!await HasTripAsync(trips, vehicle.Id, tripId, ct)) return Results.NotFound();
            if (req.Style is { } style && !(await world.GetAlbumAsync(vehicle, clock.LocalTimeZone, ct)).Styles.Contains(style))
                return ApiProblems.BadRequest("world.styleNotEarned", "No trip of this car has earned that style yet");

            await repository.ChangeKeepsakeAsync(vehicle.Id, tripId, keepsake =>
            {
                keepsake.Title = Text(req.Title);
                keepsake.Style = req.Style;
                keepsake.IsLeftOut = false;
            }, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Name a trip's stamp and choose its style. A null title shows the town it ended in, a null style the one the trip earned");

        group.MapDelete("/album/{tripId:long}", async (
            HttpContext httpContext, long tripId, ITripRepository trips, IWorldRepository repository, CancellationToken ct) =>
        {
            var vehicleId = httpContext.ResolvedVehicle().Id;
            // The star goes first: with only that done, the stamp is still there to be taken out.
            if (await trips.SetFavouriteAsync(vehicleId, tripId, false, ct) is null) return Results.NotFound();
            await repository.ChangeKeepsakeAsync(vehicleId, tripId, k => k.IsLeftOut = true, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Take a trip out of the album, and its star off. Starring the trip again puts it back, with the title, style and photo it had");

        group.MapPut("/album/{tripId:long}/photo", async (
            HttpContext httpContext, long tripId, ITripRepository trips, IWorldRepository repository, CancellationToken ct) =>
        {
            if (!await HasTripAsync(trips, httpContext.ResolvedVehicle().Id, tripId, ct)) return Results.NotFound();
            return await SetPhotoAsync(httpContext, repository, clock, async (vehicleId, photoId) =>
            {
                int? before = null;
                await repository.ChangeKeepsakeAsync(vehicleId, tripId, k => (before, k.PhotoId, k.IsLeftOut) = (k.PhotoId, photoId, false), ct);
                return before;
            }, ct);
        })
        .AcceptsPhoto()
        .WithSummary("Put a photo on a trip's stamp, in place of the one it has");

        group.MapDelete("/album/{tripId:long}/photo", async (
            HttpContext httpContext, long tripId, ITripRepository trips, IWorldRepository repository, CancellationToken ct) =>
        {
            var vehicleId = httpContext.ResolvedVehicle().Id;
            if (!await HasTripAsync(trips, vehicleId, tripId, ct)) return Results.NotFound();
            int? before = null;
            await repository.ChangeKeepsakeAsync(vehicleId, tripId, k => (before, k.PhotoId) = (k.PhotoId, null), ct);
            if (before is { } id) await repository.DeletePhotoAsync(vehicleId, id, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Take the photo off a trip's stamp, which shows its scene again");

        group.MapGet("/photos/{photoId:int}", async (HttpContext httpContext, int photoId, IWorldRepository repository, CancellationToken ct) =>
        {
            if (await repository.GetPhotoAsync(httpContext.ResolvedVehicle().Id, photoId, ct) is not { } photo) return Results.NotFound();
            // A new photo gets a new id, so this address always answers the same picture.
            httpContext.Response.Headers.CacheControl = "private, max-age=31536000, immutable";
            return Results.Bytes(photo.Content, photo.ContentType);
        })
        .Produces(StatusCodes.Status200OK, typeof(Stream), "image/jpeg", "image/png", "image/webp")
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Get a photo put with a town or a trip");

        group.MapPost("/collections", async (
            HttpContext httpContext, WorldCollectionRequest req, IWorldRepository repository, WorldService world, CancellationToken ct) =>
        {
            var vehicleId = httpContext.ResolvedVehicle().Id;
            if (Validate(req) is { } error) return ApiProblems.BadRequest(error);
            if ((await repository.ListCollectionsAsync(vehicleId, ct)).Count >= WorldLimits.MaxCollections)
                return ApiProblems.BadRequest("world.collectionLimitReached", $"A car can have at most {WorldLimits.MaxCollections} collections");
            if (await world.TownKeysAsync(req.TownIds ?? [], ct) is not { } keys) return TownUnknown();

            var saved = await repository.AddCollectionAsync(
                new TownCollection { VehicleId = vehicleId, Name = req.Name!.Trim(), TownKeys = keys }, ct);
            return Results.Ok(new WorldCollection(saved.Id, saved.Name, req.TownIds ?? []));
        })
        .Produces<WorldCollection>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .WithSummary("Put towns together under a name");

        group.MapPut("/collections/{id:int}", async (
            HttpContext httpContext, int id, WorldCollectionRequest req, IWorldRepository repository, WorldService world, CancellationToken ct) =>
        {
            if (Validate(req) is { } error) return ApiProblems.BadRequest(error);
            if (await world.TownKeysAsync(req.TownIds ?? [], ct) is not { } keys) return TownUnknown();

            var saved = await repository.UpdateCollectionAsync(httpContext.ResolvedVehicle().Id, id, c =>
            {
                c.Name = req.Name!.Trim();
                c.TownKeys = keys;
            }, ct);
            return saved is null ? Results.NotFound() : Results.Ok(new WorldCollection(saved.Id, saved.Name, req.TownIds ?? []));
        })
        .Produces<WorldCollection>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Rename a collection, or change which towns are in it");

        group.MapDelete("/collections/{id:int}", async (HttpContext httpContext, int id, IWorldRepository repository, CancellationToken ct) =>
            await repository.DeleteCollectionAsync(httpContext.ResolvedVehicle().Id, id, ct) ? Results.NoContent() : Results.NotFound())
        .Produces(StatusCodes.Status204NoContent)
        .Produces(StatusCodes.Status404NotFound)
        .WithSummary("Remove a collection; its towns stay in the passport");

        return app;
    }

    private static string? Text(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static IResult TownUnknown() => ApiProblems.BadRequest("world.townUnknown", "townIds must all be towns My world knows");

    internal static ValidationError? Validate(WorldCollectionRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Name))
            return new("world.collectionNameRequired", "name is required");
        return req.Name.Trim().Length > WorldLimits.CollectionNameMaxLength
            ? new("world.collectionNameTooLong", $"name may not exceed {WorldLimits.CollectionNameMaxLength} characters")
            : null;
    }

    private static async Task<bool> HasTripAsync(ITripRepository trips, int vehicleId, long tripId, CancellationToken ct) =>
        (await trips.GetLogEntriesAsync(vehicleId, [tripId], ct)).Count > 0;

    private static RouteHandlerBuilder AcceptsPhoto(this RouteHandlerBuilder endpoint) => endpoint
        // One byte over, so a photo of just too much is refused with a reason rather than cut off.
        .WithMetadata(new RequestSizeLimitAttribute(WorldLimits.PhotoMaxBytes + 1))
        .Accepts<Stream>("image/jpeg", "image/png", "image/webp")
        .Produces<WorldPhotoSaved>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound);

    // Saves the photo in the request, has `attach` put its id where it belongs, and removes the one
    // that was there.
    private static async Task<IResult> SetPhotoAsync(
        HttpContext httpContext, IWorldRepository repository, TimeProvider clock, Func<int, int, Task<int?>> attach, CancellationToken ct)
    {
        if (httpContext.Request.ContentLength > WorldLimits.PhotoMaxBytes) return PhotoTooLarge();
        using var body = new MemoryStream();
        await httpContext.Request.Body.CopyToAsync(body, ct);
        if (body.Length > WorldLimits.PhotoMaxBytes) return PhotoTooLarge();
        var content = body.ToArray();
        // By what the bytes are, not what the request calls them: the browser is served this back as a picture.
        if (ImageTypeOf(content) is not { } contentType)
            return ApiProblems.BadRequest("world.photoInvalid", "The photo must be a JPEG, PNG or WebP picture");

        var vehicleId = httpContext.ResolvedVehicle().Id;
        var photo = await repository.AddPhotoAsync(
            new WorldPhoto { VehicleId = vehicleId, ContentType = contentType, Content = content, CreatedAt = clock.GetUtcNow().UtcDateTime }, ct);
        int? before;
        try
        {
            before = await attach(vehicleId, photo.Id);
        }
        catch
        {
            // A photo nothing names would stay in every backup.
            await repository.DeletePhotoAsync(vehicleId, photo.Id, CancellationToken.None);
            throw;
        }
        if (before is { } id) await repository.DeletePhotoAsync(vehicleId, id, ct);
        return Results.Ok(new WorldPhotoSaved(photo.Id));
    }

    private static IResult PhotoTooLarge() =>
        ApiProblems.BadRequest("world.photoTooLarge", $"The photo may not exceed {WorldLimits.PhotoMaxBytes} bytes");

    internal static string? ImageTypeOf(ReadOnlySpan<byte> content) =>
        content.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? "image/jpeg"
        : content.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) ? "image/png"
        : content.Length > 12 && content.StartsWith("RIFF"u8) && content[8..12].SequenceEqual("WEBP"u8) ? "image/webp"
        : null;
}

/// <summary>What the driver makes of a town.</summary>
/// <param name="Kind">visit or passage; null leaves it to how long the car stayed.</param>
/// <param name="Note">Anything worth remembering, at most 500 characters.</param>
public sealed record WorldTownRequest(TownVisitKind? Kind, string? Note);

/// <summary>How a trip's stamp looks.</summary>
/// <param name="Title">At most 40 characters; null shows the town the trip ended in.</param>
/// <param name="Style">One of the album's styles; null shows the one the trip earned.</param>
public sealed record WorldStampRequest(string? Title, StampStyle? Style);

/// <summary>A collection of towns as saved or changed.</summary>
/// <param name="Name">At most 40 characters.</param>
/// <param name="TownIds">The towns in it.</param>
public sealed record WorldCollectionRequest(string? Name, int[]? TownIds);

/// <summary>The id of a photo just saved.</summary>
public sealed record WorldPhotoSaved(int PhotoId);
