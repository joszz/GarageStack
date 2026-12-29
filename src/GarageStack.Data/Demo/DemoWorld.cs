using System.Text.Json;
using GarageStack.Core.Helpers;
using GarageStack.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace GarageStack.Data.Demo;

/// <summary>
/// What a visitor finds in My world: the towns the demo cars drive through, looked up beforehand
/// (demo-towns.json, boundaries © OpenStreetMap contributors, ODbL) so the demo asks no map service
/// for them, and what a driver would have added: a note, a photo, titles and a collection.
/// </summary>
internal static class DemoWorld
{
    private const string Country = "NL";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task SeedAsync(AppDbContext db, IEnumerable<Vehicle> vehicles, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        await using (var stream = Open("demo-towns.json"))
        {
            var towns = await JsonSerializer.DeserializeAsync<DemoTown[]>(stream, Json, ct) ?? [];
            db.TownAreas.AddRange(towns.Select(t => t.ToArea(now)));
        }

        foreach (var vehicle in vehicles)
        {
            var car = DemoCars.For(vehicle.Id);
            db.TripTraces.AddRange(Traces(car, vehicle.Id));
            var photo = car.StampPhotoTrip is null ? null : new WorldPhoto
            {
                VehicleId = vehicle.Id,
                ContentType = "image/jpeg",
                Content = await ReadAsync("demo-photo.jpg", ct),
                CreatedAt = now,
            };
            if (photo is not null) db.WorldPhotos.Add(photo);
            await db.SaveChangesAsync(ct);

            db.TripKeepsakes.AddRange(car.StampTitles.Keys.Union(car.StampPhotoTrip is { } trip ? [trip] : []).Select(id => new TripKeepsake
            {
                VehicleId = vehicle.Id,
                TripId = id,
                Title = car.StampTitles.GetValueOrDefault(id),
                PhotoId = id == car.StampPhotoTrip ? photo!.Id : null,
            }));
            db.TownMarks.AddRange(car.TownNotes.Select(n => new TownMark { VehicleId = vehicle.Id, TownKey = KeyOf(n.Key), Note = n.Value }));
            db.TownCollections.AddRange(car.TownCollections.Select(c => new TownCollection
            {
                VehicleId = vehicle.Id,
                Name = c.Key,
                TownKeys = [.. c.Value.Select(KeyOf)],
            }));
        }
        await db.SaveChangesAsync(ct);

        // The demo cars name a town with its province, as "ZH|Delft".
        static string KeyOf(string town) => $"{Country}|{town}";
    }

    /// <summary>
    /// The demo trips as My world reads them, with a point every so often along the straight
    /// stretches: their fixes stand up to ten kilometres apart on a motorway, where a car reports
    /// every minute or so, and My world leaves a gap that long undiscovered.
    /// </summary>
    internal static IEnumerable<TripTrace> Traces(DemoCar car, int vehicleId)
    {
        var grid = new HexGrid(HexGrid.LatitudeFor(car.Trips.Log[0].StartLatitude));
        var points = car.Trips.All.Where(t => t.Id is not null).ToDictionary(t => t.Id!.Value, t => t.Points);
        return car.Trips.Log.Select(trip => TripTraces.Build(vehicleId, trip, grid, [.. FilledIn(points[trip.Id])], []));
    }

    private static IEnumerable<TripPoint> FilledIn(IReadOnlyList<TripPoint> points)
    {
        const double EveryKm = 2;
        for (var i = 0; i + 1 < points.Count; i++)
        {
            var (here, next) = (points[i], points[i + 1]);
            var steps = (int)Math.Ceiling(GeoHelper.Haversine(here.Latitude, here.Longitude, next.Latitude, next.Longitude) / EveryKm);
            for (var step = 0; step < Math.Max(1, steps); step++)
            {
                var share = step / (double)Math.Max(1, steps);
                yield return here with
                {
                    RecordedAt = here.RecordedAt + (next.RecordedAt - here.RecordedAt) * share,
                    Latitude = here.Latitude + (next.Latitude - here.Latitude) * share,
                    Longitude = here.Longitude + (next.Longitude - here.Longitude) * share,
                };
            }
        }
        yield return points[^1];
    }

    private static Stream Open(string name) =>
        typeof(DemoWorld).Assembly.GetManifestResourceStream($"{typeof(DemoWorld).Namespace}.{name}")
        ?? throw new InvalidOperationException($"{name} is not embedded.");

    private static async Task<byte[]> ReadAsync(string name, CancellationToken ct)
    {
        await using var stream = Open(name);
        using var content = new MemoryStream();
        await stream.CopyToAsync(content, ct);
        return content.ToArray();
    }

    private sealed record DemoTown(string Name, string Region, string Code, bool Coastal, double[]? Box, double[][][]? Outline)
    {
        public TownArea ToArea(DateTime now)
        {
            var points = Outline?.SelectMany(r => r).ToList();
            return new TownArea
            {
                TownKey = TownArea.KeyOf(Name, Region, Code, Country),
                Name = Name,
                Region = Region,
                RegionCode = Code,
                CountryCode = Country,
                MinLatitude = points?.Min(p => p[0]) ?? Box![0],
                MaxLatitude = points?.Max(p => p[0]) ?? Box![1],
                MinLongitude = points?.Min(p => p[1]) ?? Box![2],
                MaxLongitude = points?.Max(p => p[1]) ?? Box![3],
                OutlineJson = Outline is null ? null : JsonSerializer.Serialize(Outline),
                IsBox = Outline is null,
                IsCoastal = Coastal,
                FetchedAt = now,
            };
        }
    }
}
