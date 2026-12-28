namespace GarageStack.Core.Models;

/// <summary>
/// One reading that says whether the car is charging: when it arrived, the gateway's stamp on the
/// vehicle poll in the same row (null when the row holds none), and why the car stopped, if it says so.
/// </summary>
public sealed record ChargingReport(DateTime RecordedAt, DateTime? LastVehicleStateAt, string? StopReason)
{
    // The Worker's clock and the gateway's can differ a little when they run on two machines. Three
    // failed polls take longer than this.
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Whether a reading of "not charging" is the gateway's assumption rather than the car's word.
    /// After three polls without charge data the gateway (from 0.14.0-rc7) says the charge has
    /// stopped, though the car may well still be charging. It stamps refresh/lastChargeState only
    /// when charge data does arrive, so behind an assumed stop the newest stamp is older than the
    /// poll that said it. Without any stamp there is nothing to doubt the reading by.
    /// </summary>
    public bool IsAssumedStop(DateTime? newestChargeStateAt) =>
        newestChargeStateAt is { } stamp && stamp + ClockTolerance < (LastVehicleStateAt ?? RecordedAt);
}
