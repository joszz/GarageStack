using System.Security.Claims;
using GarageStack.Api.Hubs;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;

namespace GarageStack.Tests;

public class VehicleFollowersTests
{
    private readonly VehicleFollowers _followers = new();

    private sealed class Connection(string id) : HubCallerContext
    {
        public override string ConnectionId => id;
        public override string? UserIdentifier => null;
        public override ClaimsPrincipal? User => null;
        public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();
        public override IFeatureCollection Features { get; } = new FeatureCollection();
        public override CancellationToken ConnectionAborted => CancellationToken.None;
        public override void Abort() { }
    }

    private sealed class RecordingGroups : IGroupManager
    {
        public HashSet<(string Connection, string Group)> Members { get; } = [];

        public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
        {
            Members.Add((connectionId, groupName));
            return Task.CompletedTask;
        }

        public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
        {
            Members.Remove((connectionId, groupName));
            return Task.CompletedTask;
        }
    }

    private TelemetryHub Browser(string id, IGroupManager groups) =>
        new(_followers) { Context = new Connection(id), Groups = groups };

    [Fact]
    public async Task AVehicle_IsFollowedFromTheFirstBrowserThatJoins_UntilTheLastLeaves()
    {
        var groups = new RecordingGroups();
        using var phone = Browser("phone", groups);
        using var desktop = Browser("desktop", groups);
        Assert.False(_followers.Any(1));

        await phone.JoinVehicle(1);
        await desktop.JoinVehicle(1);
        Assert.Equal([("phone", "vehicle-1"), ("desktop", "vehicle-1")], groups.Members);

        await phone.LeaveVehicle(1);
        Assert.True(_followers.Any(1));

        await desktop.LeaveVehicle(1);
        Assert.False(_followers.Any(1));
        Assert.Empty(groups.Members);
    }

    // A closed tab says no goodbye: SignalR only reports the connection as gone.
    [Fact]
    public async Task ABrowserThatDisconnects_FollowsNothingAnyMore()
    {
        var groups = new RecordingGroups();
        using var phone = Browser("phone", groups);
        using var desktop = Browser("desktop", groups);
        await phone.JoinVehicle(1);
        await phone.JoinVehicle(2);
        await desktop.JoinVehicle(2);

        await phone.OnDisconnectedAsync(null);

        Assert.False(_followers.Any(1));
        Assert.True(_followers.Any(2));
    }

    [Fact]
    public void JoiningTwice_IsUndoneByLeavingOnce_AndLeavingUnjoinedDoesNothing()
    {
        _followers.Add(1, "phone");
        _followers.Add(1, "phone");
        _followers.Remove(1, "desktop");
        _followers.Remove(2, "phone");
        Assert.True(_followers.Any(1));

        _followers.Remove(1, "phone");
        Assert.False(_followers.Any(1));
    }
}
