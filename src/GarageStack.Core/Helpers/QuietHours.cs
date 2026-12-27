namespace GarageStack.Core.Helpers;

/// <summary>
/// The hours no notification goes out that can wait for the morning: a service that comes due, a
/// tyre swap, a reminder. A warning that is worth waking up for, such as rain on an open window,
/// does not ask here.
/// </summary>
public static class QuietHours
{
    /// <summary>The hour of the morning, on the server's clock (TZ), from which they go out.</summary>
    public const int UntilHour = 8;

    /// <summary>Whether it is that early now.</summary>
    public static bool AreNow(TimeProvider time) => Include(time.GetLocalNow().DateTime);

    /// <summary>Whether <paramref name="local"/>, on the server's clock, is that early.</summary>
    public static bool Include(DateTime local) => local.Hour < UntilHour;
}
