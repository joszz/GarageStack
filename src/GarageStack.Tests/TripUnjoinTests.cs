using System.Text.Json;
using System.Text.Json.Nodes;
using GarageStack.Core.Helpers;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

public class TripUnjoinTests
{
    private static readonly CommutePlace[] Places =
    [
        new() { Kind = CommutePlaceKind.Home, Latitude = 52.0, Longitude = 5.0 },
        new() { Kind = CommutePlaceKind.Work, Latitude = 52.2, Longitude = 5.0 },
    ];

    [Fact]
    public void APurposeSomeoneChose_StaysAsItWas()
    {
        Assert.Equal(TripPurpose.Private, TripUnjoin.Purpose(TripPurpose.Private, true, 52.0, 5.0, 52.2, 5.0, Places));
        Assert.Null(TripUnjoin.Purpose(null, true, 52.0, 5.0, 52.2, 5.0, Places));
    }

    [Fact]
    public void APurposeNobodyChose_FollowsHomeAndWorkAsTheyAreNow()
    {
        Assert.Equal(TripPurpose.Commute, TripUnjoin.Purpose(null, false, 52.0, 5.0, 52.2, 5.0, Places));
        Assert.Null(TripUnjoin.Purpose(TripPurpose.Commute, false, 52.0, 5.0, 52.2, 5.0, []));
    }

    [Fact]
    public void AStar_ComesBackWithTheTrip_AndASnapshotFromBeforeStars_ReadsAsNone()
    {
        var starred = new Trip { Id = 7, PointsJson = "[]", IsFavourite = true };
        var json = JsonSerializer.Serialize(TripSnapshot.From(starred));
        var older = JsonNode.Parse(json)!.AsObject();
        older.Remove(nameof(TripSnapshot.IsFavourite));

        var restored = new Trip();
        JsonSerializer.Deserialize<TripSnapshot>(json)!.ApplyTo(restored);
        var restoredFromOlder = new Trip { IsFavourite = true };
        older.Deserialize<TripSnapshot>()!.ApplyTo(restoredFromOlder);

        Assert.True(restored.IsFavourite);
        Assert.False(restoredFromOlder.IsFavourite);
    }
}
