using System.Net;
using System.Text.Json;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

/// <summary>Where the car goes, end to end on the demo's trips.</summary>
public sealed class VisitedPlaceEndpointTests : ApiHostTests
{
    [Fact]
    public async Task VisitedPlaces_ListTheDemosPlaces_AndTheVisitsToEach()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = DemoUsername, password = DemoPassword, rememberMe = false },
            ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var vin = (await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct))[0].GetProperty("vin").GetString();
        var url = $"/api/vehicles/{vin}/visited-places";

        var places = (await client.GetFromJsonAsync<List<VisitedPlace>>(url, ct))!;

        Assert.Contains(places, p => p.Saved?.Kind == CommutePlaceKind.Home);
        Assert.Equal(places.OrderByDescending(p => p.Visits).ThenByDescending(p => p.LastVisitAt), places);

        var visits = (await client.GetFromJsonAsync<List<PlaceVisit>>($"{url}/{places[0].LatestTripId}/visits", ct))!;
        Assert.Equal(places[0].Visits, visits.Count);
        Assert.Equal(places[0].LatestTripId, visits[0].TripId);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{url}/999999/visits", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"{url}?from=2026-02-01Z&to=2026-01-01Z", ct)).StatusCode);
    }
}
