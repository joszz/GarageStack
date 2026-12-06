using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.Extensions.Localization;

namespace GarageStack.Worker.Services;

/// <summary>
/// Tells how long a run of a favourite route took, against how long the route usually takes, once
/// <see cref="TripRecorderService"/> has saved the trip: "Home to the office: 24 min", "3 min faster
/// than usual (27 min)". Only routes that ask for it (<see cref="FavouriteRoute.Notify"/>), and only
/// a trip that ended a little while ago: history saved after the Worker was down, or a first run on
/// a fresh install, is not news.
/// </summary>
public sealed class FavouriteRouteAlerts(
    ILogger logger,
    IPushSender pushSender,
    IStringLocalizer<NotificationStrings> strings)
{
    /// <summary>How long after it ended a trip is still told about. Trips are saved within ten minutes.</summary>
    public static readonly TimeSpan Fresh = TimeSpan.FromMinutes(30);

    /// <summary>The trips just saved for a vehicle: tells each that runs a route asking for it.</summary>
    public async Task TripsSavedAsync(
        int vehicleId,
        IReadOnlyList<TripLogEntry> saved,
        DateTime now,
        IFavouriteRouteRepository routes,
        ITripRepository trips,
        CancellationToken ct)
    {
        var fresh = saved.Where(trip => !trip.IsHidden && now - trip.EndedAt <= Fresh).ToList();
        if (fresh.Count == 0) return;
        var watched = (await routes.ListAsync(vehicleId, ct)).Where(route => route.Notify).ToList();
        if (watched.Count == 0) return;

        foreach (var trip in fresh)
        {
            // One notification per trip, for the first route it runs, as the trip log names one.
            if (watched.FirstOrDefault(route => FavouriteRouteRule.Matches(route, trip)) is not { } route) continue;

            // The usual is the route's other runs: this one is already saved among them.
            var others = (await trips.GetRouteRunsAsync(vehicleId, route, ct)).Where(run => run.Id != trip.Id).ToList();
            var seconds = Seconds(trip);
            logger.LogInformation("Vehicle {VehicleId} finished a run of favourite route {RouteId}", vehicleId, route.Id);
            await pushSender.SendToAllAsync(
                strings["FavouriteRouteTitle", route.Name, Duration(seconds)],
                Body(seconds, RouteRunSummary.From(others).TypicalSeconds),
                ct, NotificationCategories.FavouriteRoute, vehicleId);
        }
    }

    // Whole minutes, the difference too: a run a few seconds off the usual took as long as usual.
    internal string Body(int seconds, int? usualSeconds)
    {
        if (usualSeconds is not { } usual) return strings["FavouriteRouteFirstBody"];
        var difference = Minutes(seconds) - Minutes(usual);
        return difference switch
        {
            0 => strings["FavouriteRouteUsualBody", Duration(usual)],
            < 0 => strings["FavouriteRouteFasterBody", -difference, Duration(usual)],
            _ => strings["FavouriteRouteSlowerBody", difference, Duration(usual)],
        };
    }

    internal string Duration(int seconds)
    {
        var minutes = Minutes(seconds);
        return minutes < 60
            ? strings["DurationMinutes", minutes]
            : strings["DurationHoursMinutes", minutes / 60, minutes % 60];
    }

    private static int Minutes(int seconds) => (int)Math.Round(seconds / 60.0, MidpointRounding.AwayFromZero);

    private static int Seconds(TripLogEntry trip) => (int)Math.Max(0, (trip.EndedAt - trip.StartedAt).TotalSeconds);
}
