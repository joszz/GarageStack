using GarageStack.Core.Models;

namespace GarageStack.Worker.Services;

/// <summary>
/// Whether phone GPS is standing still, and why: <see cref="PhoneFusionService"/> says so here and
/// <see cref="WorkerHeartbeatService"/> passes it on to the API, so the app can show it.
/// </summary>
public sealed class PhoneFusionState
{
    private volatile PhoneFusionPause? _paused;

    public PhoneFusionPause? Paused => _paused;

    /// <summary>Keeps when it began while the same pause goes on, whatever the reason turns into.</summary>
    public void Pause(string reason, DateTime now) => _paused = new(reason, _paused?.Since ?? now);

    public void Resume() => _paused = null;
}
