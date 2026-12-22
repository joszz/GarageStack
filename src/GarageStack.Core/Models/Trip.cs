namespace GarageStack.Core.Models;

/// <summary>
/// A finished trip, saved by the Worker once no later fix can extend it. Its fixes are saved with
/// it, so a trip no longer has to be cut from the raw telemetry every time it is shown. The trip
/// log adds what only the driver knows (purpose, notes) and what is worth keeping for good once
/// known (the addresses at either end).
/// </summary>
public class Trip
{
    public const int NotesMaxLength = 500;

    public long Id { get; set; }
    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;

    public DateTime StartedAt { get; set; }
    public DateTime EndedAt { get; set; }
    public double DistanceKm { get; set; }
    public int PointCount { get; set; }

    /// <summary>
    /// The trip's points as a JSON array of <see cref="TripPoint"/>, oldest first: the route as it
    /// is now, edited or not, so everything that draws or counts a trip reads it the same way.
    /// </summary>
    public string PointsJson { get; set; } = "[]";

    /// <summary>
    /// The points as recorded, copied from <see cref="PointsJson"/> on the first edit so the trip
    /// can be reset. Null for a trip nobody edited.
    /// </summary>
    public string? OriginalPointsJson { get; set; }

    /// <summary>When the route was last edited, or null while it is as recorded.</summary>
    public DateTime? EditedAt { get; set; }

    /// <summary>
    /// No poll caught the car driving it (<see cref="Helpers.UnseenTrip.IsUnseen"/>): the route is a
    /// line between where it stood. Set wherever <see cref="PointsJson"/> is.
    /// </summary>
    public bool IsUnseen { get; set; }

    public PhoneFusionOutcome? PhoneFusion { get; set; }
    public DateTime? PhoneFusionAt { get; set; }

    // The first and last fix, kept beside the fixes so the trip log can list a year of trips
    // without reading every fix of every one of them.
    public double StartLatitude { get; set; }
    public double StartLongitude { get; set; }
    public double EndLatitude { get; set; }
    public double EndLongitude { get; set; }

    // Read off the fixes when the trip is saved, so a period of trip summaries (the statistics
    // page, a year at a time) need not read every fix again. Null on a trip saved before these
    // existed until housekeeping works them out (ITripRepository.FillSpeedFiguresAsync).
    public double? MaxSpeedKmh { get; set; }
    public double? AvgMovingSpeedKmh { get; set; }
    public int? MovingSpeedSamples { get; set; }

    /// <summary>The odometer when the trip started, or null when the car had not reported one yet.</summary>
    public double? OdometerStartKm { get; set; }

    /// <summary>The odometer once the car had parked, or null when it reported none.</summary>
    public double? OdometerEndKm { get; set; }

    /// <summary>The battery readings as the car left.</summary>
    public double? BatteryStartSocPercent { get; set; }
    public double? BatteryStartHvSocKwh { get; set; }
    public double? BatteryStartHvTotalCapacityKwh { get; set; }

    /// <summary>The battery readings once the car had parked.</summary>
    public double? BatteryEndSocPercent { get; set; }
    public double? BatteryEndHvSocKwh { get; set; }
    public double? BatteryEndHvTotalCapacityKwh { get; set; }

    /// <summary>
    /// What the day counter (powerUsageOfDay) rose by from the trip's start until the car had
    /// parked, in the counter's own unit: fuel in hundredths of a litre on a plain hybrid, kWh on a
    /// plug-in car (<see cref="Helpers.TripCounterUse"/>). Null when too few readings came.
    /// </summary>
    public double? CounterUsed { get; set; }

    /// <summary>
    /// How many counter readings <see cref="CounterUsed"/> came from. Null on a trip saved before it
    /// existed until housekeeping works it out (ITripRepository.FillCounterUseAsync); 0 marks a trip
    /// whose car sent none, so it is not looked at again.
    /// </summary>
    public int? CounterReadings { get; set; }

    /// <summary>
    /// The address at either end, as a JSON <see cref="PlaceAddress"/>. Null until the trip log
    /// has looked it up. Kept here rather than in the geocode cache, which expires: a trip log
    /// kept for a year has to show the same address in twelve months.
    /// </summary>
    public string? StartPlaceJson { get; set; }
    public string? EndPlaceJson { get; set; }

    public TripPurpose? Purpose { get; set; }

    /// <summary>
    /// Whether someone chose <see cref="Purpose"/>, including choosing none. Only trips nobody chose
    /// for are labelled automatically, and moving home or work re-labels only those.
    /// </summary>
    public bool PurposeIsManual { get; set; }

    public string? Notes { get; set; }

    /// <summary>
    /// Kept out of the map, the statistics, the dashboard and the trip log's totals and export: a
    /// positioning glitch or a trip nobody wants counted. Hidden rather than deleted, so it can be
    /// shown again, and so nothing that records trips again ever brings it back unasked.
    /// </summary>
    public bool IsHidden { get; set; }

    /// <summary>
    /// Starred by the driver, a drive worth finding again: the trip log can list only these.
    /// </summary>
    public bool IsFavourite { get; set; }

    /// <summary>Who drove it (<see cref="VehicleDriver"/>); null while nobody is known.</summary>
    public int? DriverId { get; set; }

    /// <summary>
    /// Whether someone chose <see cref="DriverId"/>. Only a driver the phones set is set again when
    /// the drivers or their phones change.
    /// </summary>
    public bool DriverIsManual { get; set; }

    /// <summary>The drivers one of whose phones travelled in the trip; two or more ask who drove.</summary>
    public List<int> OnBoardDriverIds { get; set; } = [];

    /// <summary>The phones phone fusion found travelling in the trip, as <see cref="PhoneFix.TrackerId"/> names them.</summary>
    public List<string> PhoneTrackerIds { get; set; } = [];

    /// <summary>Who drove it, as the trip repositories pass it around.</summary>
    public TripDriverLabel DriverLabel
    {
        get => new(DriverId, DriverIsManual, OnBoardDriverIds, PhoneTrackerIds);
        set
        {
            DriverId = value.DriverId;
            DriverIsManual = value.IsManual;
            OnBoardDriverIds = [.. value.OnBoard];
            PhoneTrackerIds = [.. value.Phones];
        }
    }

    /// <summary>
    /// The two trips this one was joined from, as a JSON <see cref="TripJoinSnapshot"/>, so the join
    /// can be undone. Null for a trip that was never joined, or joined before this was kept.
    /// </summary>
    public string? JoinedFromJson { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
