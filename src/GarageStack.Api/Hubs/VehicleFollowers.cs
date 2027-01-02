namespace GarageStack.Api.Hubs;

/// <summary>
/// Which browsers follow which vehicle, since SignalR does not say whether a group has anyone in
/// it. Live updates are worked out only for a vehicle somebody watches.
/// </summary>
public sealed class VehicleFollowers
{
    private readonly Lock _lock = new();
    private readonly Dictionary<int, HashSet<string>> _connections = [];

    public void Add(int vehicleId, string connectionId)
    {
        lock (_lock)
        {
            if (!_connections.TryGetValue(vehicleId, out var followers))
                _connections[vehicleId] = followers = [];
            followers.Add(connectionId);
        }
    }

    public void Remove(int vehicleId, string connectionId)
    {
        lock (_lock)
        {
            if (_connections.TryGetValue(vehicleId, out var followers) && followers.Remove(connectionId) && followers.Count == 0)
                _connections.Remove(vehicleId);
        }
    }

    /// <summary>The browser is gone, whatever it followed.</summary>
    public void RemoveAll(string connectionId)
    {
        lock (_lock)
        {
            foreach (var vehicleId in _connections.Keys.ToList())
                Remove(vehicleId, connectionId);
        }
    }

    public bool Any(int vehicleId)
    {
        lock (_lock) return _connections.ContainsKey(vehicleId);
    }
}
