namespace GarageStack.Worker.Services;

/// <summary>
/// Sends a command again when the car refused it only for being busy. Woken after a night's
/// sleep, the car can still be busy with another command (such as the gateway's status refresh)
/// when the next one arrives, and asks to try again later.
/// </summary>
public static class BusyCarRetry
{
    /// <summary>How often a command the car refused as busy goes again.</summary>
    public const int Retries = 3;

    /// <summary>The usual wait before a busy car gets the command again: about as long as one command takes.</summary>
    public static readonly TimeSpan DefaultDelay = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Sends <paramref name="command"/> and, while the car answers busy, sends it again after
    /// <paramref name="delay"/>, up to <see cref="Retries"/> times. <paramref name="onBusy"/> hears
    /// of each retry, counted from 1.
    /// </summary>
    public static async Task<CommandAnswer> SendWhenFreeAsync(
        this IVehicleCommandClient commands,
        string vin,
        string command,
        string value,
        TimeSpan delay,
        TimeProvider time,
        Action<int>? onBusy,
        CancellationToken ct)
    {
        for (var retry = 1; ; retry++)
        {
            var answer = await commands.SendAsync(vin, command, value, ct);
            if (!answer.CarBusy || retry > Retries) return answer;

            onBusy?.Invoke(retry);
            await Task.Delay(delay, time, ct);
        }
    }
}
