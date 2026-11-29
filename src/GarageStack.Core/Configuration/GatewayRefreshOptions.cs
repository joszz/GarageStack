using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace GarageStack.Core.Configuration;

/// <summary>
/// How often the SAIC gateway asks the car for its state, when GarageStack's own configuration says
/// (GATEWAY_REFRESH_DRIVING_SECONDS and the three beside it). The gateway reads these only as MQTT
/// messages, one per car, so the API publishes each one that is set to every car, retained: the
/// broker keeps it, and the gateway takes it again whenever it starts. One left unset is never
/// sent, so whatever Home Assistant or a hand-sent message set stays.
/// </summary>
public sealed class GatewayRefreshOptions
{
    /// <summary>
    /// One of the gateway's refresh periods: the configuration key that sets it, its topic under
    /// the car's (without "/set"), and the range Home Assistant's own field for it allows. A value
    /// outside the range is taken as its nearest end, so a typo cannot have a parked car asked
    /// every minute and its 12 V battery drained.
    /// </summary>
    public sealed record Period(string Key, string Subtopic, int MinSeconds, int MaxSeconds);

    private const int Hour = 60 * 60;

    public static readonly IReadOnlyList<Period> Periods =
    [
        new("GatewayRefresh:DrivingSeconds", "refresh/period/active", 30, Hour),
        new("GatewayRefresh:ParkedSeconds", "refresh/period/inActive", Hour, 5 * 24 * Hour),
        new("GatewayRefresh:AfterSwitchOffSeconds", "refresh/period/afterShutdown", 30, 12 * Hour),
        new("GatewayRefresh:GraceSeconds", "refresh/period/inActiveGrace", 30, 12 * Hour),
    ];

    /// <summary>A period that is set: the value to send, and whether it had to be brought into range.</summary>
    public sealed record Setting(Period Period, int Seconds, bool Adjusted);

    /// <summary>The periods that are set, in the order of <see cref="Periods"/>. Empty when none is.</summary>
    public IReadOnlyList<Setting> Settings { get; init; } = [];

    /// <summary>
    /// Reads the periods. A blank or unreadable value counts as unset; a whole number of seconds
    /// outside a period's range becomes the nearest end of it.
    /// </summary>
    public static GatewayRefreshOptions From(IConfiguration configuration)
    {
        var settings = new List<Setting>();
        foreach (var period in Periods)
        {
            if (!int.TryParse(configuration[period.Key], NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds))
                continue;
            var inRange = Math.Clamp(seconds, period.MinSeconds, period.MaxSeconds);
            settings.Add(new Setting(period, inRange, inRange != seconds));
        }

        return new GatewayRefreshOptions { Settings = settings };
    }

    /// <summary>
    /// The retained messages that hand one car the periods: each on the gateway's
    /// saic/{account}/vehicles/{VIN}/{period}/set topic, with the seconds as its payload.
    /// </summary>
    public IReadOnlyList<(string Topic, string Payload)> Messages(string saicUser, string vin) =>
        [.. Settings.Select(s => (
            $"saic/{saicUser}/vehicles/{vin}/{s.Period.Subtopic}/set",
            s.Seconds.ToString(CultureInfo.InvariantCulture)))];
}
