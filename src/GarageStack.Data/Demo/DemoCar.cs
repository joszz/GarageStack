using GarageStack.Core.Models;

namespace GarageStack.Data.Demo;

/// <summary>
/// One demo car: what it is, where it lives, and how it is driven and charged. Its trips, its
/// telemetry history and its live reading are all built from this, so each car tells a story of its
/// own and switching between them shows a different car instead of the same numbers twice.
/// </summary>
internal sealed class DemoCar
{
    private readonly Lazy<DemoTrips> _trips;
    private readonly Lazy<DemoHistory> _history;

    public DemoCar()
    {
        _trips = new(() => new DemoTrips(this), LazyThreadSafetyMode.ExecutionAndPublication);
        _history = new(() => new DemoHistory(this), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public required Vehicle Vehicle { get; init; }

    /// <summary>
    /// Whether the car sends its own distance since the last charge. One that does not has it worked
    /// out from the odometer, as for a real car like that, which the dashboard shows as approximate.
    /// </summary>
    public bool ReportsDistanceSinceCharge { get; init; } = true;

    /// <summary>Whether the car counts its day's distance itself; if not, the dashboard shows it worked out from the odometer.</summary>
    public bool ReportsDayDistance { get; init; } = true;

    /// <summary>
    /// Whether the car sends a live electric range. One that sends its rated range instead has it
    /// worked out from the state of charge, as for a real car like that (RatedElectricRange), which
    /// the dashboard shows as approximate.
    /// </summary>
    public bool ReportsLiveElectricRange { get; init; } = true;

    /// <summary>Seeds the history's randomness: each car's readings differ, and stay the same on every start.</summary>
    public required int Seed { get; init; }

    /// <summary>Where the car stands overnight and charges at home.</summary>
    public required (double Latitude, double Longitude) Home { get; init; }

    /// <summary>The odometer the car reports right now.</summary>
    public required double CurrentOdometerKm { get; init; }

    /// <summary>The traction battery, in kWh, and what the car covers on a full one.</summary>
    public required double CapacityKwh { get; init; }

    public required double FullBatteryRangeKm { get; init; }

    public required double NominalVoltage { get; init; }

    /// <summary>What a drive takes from the battery, a little more or less by traffic and weather.</summary>
    public required double KwhPerKmMin { get; init; }

    public required double KwhPerKmMax { get; init; }

    /// <summary>What the trip in progress has taken so far, at the middle of that range.</summary>
    public double InProgressKwhPerKm => (KwhPerKmMin + KwhPerKmMax) / 2;

    /// <summary>Plugged in in the evening when the battery is below this, and charged up to the target.</summary>
    public required double ChargeBelowPercent { get; init; }

    public required double ChargeTargetPercent { get; init; }

    /// <summary>
    /// Every how many home charges one goes unseen, 0 for none: the car charges on a timer while it
    /// sleeps and is next read when it wakes, with only its own last start and end times to tell
    /// (#570). The charge history rebuilds such a charge from those.
    /// </summary>
    public int UnseenChargeEvery { get; init; }

    /// <summary>What the wall box at home gives, in kW.</summary>
    public required double HomeChargerKw { get; init; }

    /// <summary>Public fast chargers the car calls at now and then; none for a car that never fast-charges.</summary>
    public IReadOnlyList<(double Latitude, double Longitude)> FastChargers { get; init; } = [];

    /// <summary>The fuel tank and what the engine burns. A battery car keeps one too, for when the
    /// settings switch it to a hybrid.</summary>
    public required double FuelTankLitres { get; init; }

    public required double LitresPer100Km { get; init; }

    /// <summary>What a full tank covers.</summary>
    public double FuelRangeKm => FuelTankLitres / LitresPer100Km * 100;

    /// <summary>
    /// A plug-in hybrid drives on the battery until it is down to <see cref="HybridFloorPercent"/>
    /// and on fuel after that. A battery car burns its make-believe fuel on every kilometre.
    /// </summary>
    public bool ElectricFirst { get; init; }

    public double HybridFloorPercent { get; init; } = 15;

    /// <summary>The generated year before the demo trips: a weekday commute each way, and the odd weekend outing.</summary>
    public required (double Min, double Max) CommuteKm { get; init; }

    public required (double Min, double Max) OutingKm { get; init; }

    /// <summary>Tyre pressures when nothing is wrong, in bar.</summary>
    public required double FrontTyreBar { get; init; }

    public required double RearTyreBar { get; init; }

    /// <summary>Days the rear right tyre has been losing air, for the slow-puncture alert; 0 for none.</summary>
    public int SlowLeakDays { get; init; }

    /// <summary>
    /// Days the 12 V battery has been weakening, its resting voltage sinking a little every day,
    /// for the 12 V history to show a battery on its way out; 0 for a healthy one.
    /// </summary>
    public int AuxBatteryWeakeningDays { get; init; }

    /// <summary>The 12 V battery's resting voltage.</summary>
    public required double AuxBatteryVolts { get; init; }

    /// <summary>The charging schedule the car reports: when it starts and stops.</summary>
    public required (string Start, string End) ChargingSchedule { get; init; }

    /// <summary>
    /// The car's trips, oldest first: finished ones with an id, and at most one in progress (no id),
    /// started last. Built from the moment the demo starts.
    /// </summary>
    public required Func<DateTime, IReadOnlyList<TripDto>> BuildTrips { get; init; }

    /// <summary>
    /// The road on from where the trip in progress has got to, as latitude, longitude and speed in
    /// km/h, starting at that trip's last fix: the Demo Controls drive the car along it
    /// (DemoStatusOverrideDto.DrivenOnKm). Empty for a car that is not on the road.
    /// </summary>
    public IReadOnlyList<(double Lat, double Lon, double SpeedKmh)> RoadAhead { get; init; } = [];

    /// <summary>The purpose a visitor finds on each trip, by id; trips left out are unclassified.</summary>
    public IReadOnlyDictionary<long, TripPurpose> Purposes { get; init; } = new Dictionary<long, TripPurpose>();

    public IReadOnlyDictionary<long, string> Notes { get; init; } = new Dictionary<long, string>();

    /// <summary>Trips a visitor finds starred, by id.</summary>
    public IReadOnlySet<long> Favourites { get; init; } = new HashSet<long>();

    /// <summary>What a visitor finds the starred trips called in My world's album, by id; the rest go by their destination.</summary>
    public IReadOnlyDictionary<long, string> StampTitles { get; init; } = new Dictionary<long, string>();

    /// <summary>The starred trip a visitor finds a photo on.</summary>
    public long? StampPhotoTrip { get; init; }

    /// <summary>The notes on towns in My world's passport, by province and town ("ZH|Delft").</summary>
    public IReadOnlyDictionary<string, string> TownNotes { get; init; } = new Dictionary<string, string>();

    /// <summary>The collections of towns in My world's passport, by name.</summary>
    public IReadOnlyDictionary<string, string[]> TownCollections { get; init; } = new Dictionary<string, string[]>();

    /// <summary>
    /// The favourite routes a visitor finds saved, from home to where a few of the car's trips go,
    /// so the routes page has runs to compare.
    /// </summary>
    public IReadOnlyList<DemoRoute> FavouriteRoutes { get; init; } = [];

    /// <summary>
    /// The places a visitor finds saved: home, work and a few others with a purpose of their own,
    /// set where some of the unclassified trips start or end, so the trip log shows automatic labels.
    /// </summary>
    public IReadOnlyList<DemoPlace> Places { get; init; } = [];

    /// <summary>Trips a phone travelled in, fused as the Worker fuses them.</summary>
    public IReadOnlySet<long> PhoneTrips { get; init; } = new HashSet<long>();

    /// <summary>Of <see cref="PhoneTrips"/>, those a second phone came along on: the trip log asks who drove.</summary>
    public IReadOnlySet<long> SharedPhoneTrips { get; init; } = new HashSet<long>();

    /// <summary>The people a visitor finds named as the car's drivers, with their phones.</summary>
    public IReadOnlyList<DemoDriver> Drivers { get; init; } = [];

    /// <summary>What the day counter counts per 100 km on a trip, by trip id: the trip log's figure.</summary>
    public required Func<long, double> CounterPer100Km { get; init; }

    public DemoTrips Trips => _trips.Value;

    public DemoHistory History => _history.Value;
}

/// <summary>A favourite route the demo starts with: its name and two ends.</summary>
public sealed record DemoRoute(string Name, (double Latitude, double Longitude) Start, (double Latitude, double Longitude) End);

/// <summary>
/// Someone who drives a demo car and the phone they carry: <see cref="FirstPhone"/> is the
/// Dawarich demo tracker, <see cref="SecondPhone"/> a phone with the app installed.
/// </summary>
public sealed record DemoDriver(string Name, string Phone)
{
    public const string FirstPhone = "demo-phone";
    public const string SecondPhone = PhonePosition.TrackerPrefix + "demo-passenger";
}

/// <summary>
/// A place the demo starts with: its kind, name, position, for another place its purpose, and the
/// charge level below which leaving the car there unplugged sends a reminder.
/// </summary>
public sealed record DemoPlace(
    CommutePlaceKind Kind, string? Label, (double Latitude, double Longitude) At, TripPurpose? Purpose = null,
    int? PlugInBelowPercent = null);
