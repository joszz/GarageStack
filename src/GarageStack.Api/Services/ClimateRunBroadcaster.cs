using GarageStack.Api.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace GarageStack.Api.Services;

/// <summary>
/// Tells every open page of a car that its climate run changed, so each reads it again: the
/// Api's own starts, extends and stops, and the Worker's restarts and ends (raised on the
/// climate_run_changed channel).
/// </summary>
public sealed class ClimateRunBroadcaster(IHubContext<TelemetryHub> hubContext, ILogger<ClimateRunBroadcaster> logger)
{
    public const string EventName = "climateRunChanged";

    public async Task ChangedAsync(int vehicleId, CancellationToken ct)
    {
        try
        {
            await hubContext.Clients.Group(TelemetryHub.GroupFor(vehicleId)).SendAsync(EventName, vehicleId, ct);
        }
        catch (Exception ex)
        {
            // A page that misses it reads the run again the next time it opens the climate card.
            logger.LogWarning(ex, "Failed to broadcast {Event} for vehicleId={VehicleId}", EventName, vehicleId);
        }
    }
}
