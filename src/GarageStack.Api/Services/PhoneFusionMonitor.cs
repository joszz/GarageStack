using GarageStack.Core.Models;

namespace GarageStack.Api.Services;

/// <summary>
/// Whether phone GPS is standing still, as the Worker's heartbeat last said (or the demo panel).
/// The Worker combines the phone's positions with the trips, so only it knows.
/// </summary>
public sealed class PhoneFusionMonitor
{
    private volatile PhoneFusionPause? _paused;

    public PhoneFusionPause? Paused => _paused;

    /// <summary>How many trips the demo says are waiting, as its own were never combined. Null outside it.</summary>
    public int? DemoWaitingTrips { get; private set; }

    public void Record(PhoneFusionPause? paused) => _paused = paused;

    public void Play(PhoneFusionPause? paused, int waitingTrips)
    {
        DemoWaitingTrips = waitingTrips;
        Record(paused);
    }
}
