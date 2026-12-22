namespace GarageStack.Core.Models;

/// <summary>
/// Someone who drives the car, known by the phones they carry: a trip those phones travelled in
/// (<see cref="Helpers.TripPhoneFusion"/>) was driven by them, unless someone else's phone came
/// along too, when the trip log asks who drove. Kept per car, as trips are.
/// </summary>
public class VehicleDriver
{
    public const int MaxPerVehicle = 10;
    public const int NameMaxLength = 40;
    /// <summary>A driver's phones: as many as a car can link Dawarich trackers.</summary>
    public const int MaxPhones = VehiclePhoneTracker.MaxTrackers;

    public int Id { get; set; }
    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;

    public string Name { get; set; } = "";

    /// <summary>
    /// The phones they carry, as <see cref="PhoneFix.TrackerId"/> names them: a Dawarich tracker's
    /// id, or <see cref="PhonePosition.TrackerPrefix"/> and the id the installed app made for itself.
    /// A phone belongs to one driver of the car at most.
    /// </summary>
    public List<string> TrackerIds { get; set; } = [];
}

/// <summary>
/// Who drove a trip, as both trip repositories keep it: the driver (null for nobody known), whether
/// someone chose them rather than the phones, the drivers whose phones were on board, and those
/// phones. One driver on board drove; with two or more nobody is set until someone picks.
/// </summary>
public sealed record TripDriverLabel(
    int? DriverId, bool IsManual, IReadOnlyList<int> OnBoard, IReadOnlyList<string> Phones)
{
    public static readonly TripDriverLabel None = new(null, false, [], []);
}
