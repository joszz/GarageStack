using System.Text.Json.Serialization;

namespace GarageStack.Core.Models;

/// <summary>
/// Home, a work place or any other place a car goes to, for labelling trips automatically
/// (<see cref="Helpers.CommuteRule"/>): trips between home and work are commutes, and a trip that
/// ends at another place, or starts at one and ends at home or work, takes the purpose chosen for
/// that place.
/// Kept per car rather than per account: trips belong to the car, and the Worker labels them as
/// it saves them, with nobody signed in.
/// </summary>
public class CommutePlace
{
    public int Id { get; set; }
    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;

    public CommutePlaceKind Kind { get; set; }

    /// <summary>
    /// What a trip to or from this place is for. Set for an <see cref="CommutePlaceKind.Other"/>
    /// place and null for home and work, whose trips are labelled by the commute rule.
    /// </summary>
    public TripPurpose? Purpose { get; set; }

    /// <summary>A name, such as "Office Utrecht". Optional for home and work, required for another place.</summary>
    public string? Label { get; set; }

    public double Latitude { get; set; }
    public double Longitude { get; set; }

    /// <summary>
    /// How far from <see cref="Latitude"/>/<see cref="Longitude"/> a trip may end and still count
    /// as here: a car parks down the street or in a garage, not on the pin.
    /// </summary>
    public int RadiusMeters { get; set; } = CommutePlaceLimits.DefaultRadiusMeters;

    /// <summary>
    /// Whether the car reaching or leaving this place sends a notification. Off until asked for:
    /// home and work are set up for the trip log, and a push on every commute is not what that asks.
    /// </summary>
    public bool Notify { get; set; }

    /// <summary>
    /// A car that can charge and is left here below this charge level, without the charger
    /// connected, sends a reminder to plug it in. Null leaves it off.
    /// </summary>
    public int? PlugInBelowPercent { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

[JsonConverter(typeof(CommutePlaceKindJsonConverter))]
public enum CommutePlaceKind
{
    [JsonStringEnumMemberName("home")]
    Home,

    [JsonStringEnumMemberName("work")]
    Work,

    /// <summary>Any other place, such as a relative's home or a place to have lunch, with a purpose of its own.</summary>
    [JsonStringEnumMemberName("other")]
    Other,
}

/// <summary>Reads and writes a kind by name only, as <see cref="TripPurposeJsonConverter"/> does.</summary>
public sealed class CommutePlaceKindJsonConverter()
    : JsonStringEnumConverter<CommutePlaceKind>(namingPolicy: null, allowIntegerValues: false);

public static class CommutePlaceLimits
{
    public const int LabelMaxLength = 60;
    public const int MinRadiusMeters = 50;
    public const int MaxRadiusMeters = 1000;
    public const int DefaultRadiusMeters = 250;

    // Home, a few offices, and the places a driver goes to again and again.
    public const int MaxPerVehicle = 30;

    public const int PlugInMinPercent = 10;
    public const int PlugInMaxPercent = 100;
    public const int PlugInStepPercent = 10;

    /// <summary>A charge level to remind below: 10 to 100 %, in steps of 10.</summary>
    public static bool IsValidPlugInPercent(int percent) =>
        percent is >= PlugInMinPercent and <= PlugInMaxPercent && percent % PlugInStepPercent == 0;
}
