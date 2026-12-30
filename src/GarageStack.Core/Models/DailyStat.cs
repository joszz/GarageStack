namespace GarageStack.Core.Models;

/// <summary>
/// One local day for the statistics page: the averages of what the car reported that day, and the
/// day's total off its energy counter. A value is null when the car reported none of it that day.
/// <c>CounterTotal</c> is in the counter's own unit: kWh out of the traction battery on a plug-in
/// car, hundredths of a litre of fuel on a plain hybrid (see the frontend's utils/energy).
/// <c>SinceChargeTotal</c> is the same day read off the since-last-charge counter instead, and
/// <c>CounterUnbacked</c> says the day counter rose more than that counter allows, which is how
/// a car whose day counter cannot be trusted shows itself (issue #551). The frontend decides
/// which of the two to show, because only it knows whether the car plugs in.
/// <c>DistanceKm</c> is the day's total off the car's distance-of-the-day counter, read the same
/// way as <c>CounterTotal</c>, so the two pair up into an efficiency for the same stretch of driving.
/// Where the car sends neither counter, the distance is what the odometer gained and a BEV's energy
/// what its battery lost (<c>BatteryUse</c>), so the two still describe the same driving.
/// <c>EnergyUnknown</c> says such a car drove that day and what it used is not known (a charge hid part
/// of it), so a total over a period with that day in it falls short of the distance beside it. Never
/// set for a car that counts.
/// <c>ExteriorTemperature</c> is the mean of the day's outside temperature readings, in degrees
/// Celsius and without a 0 the car sent unmeasured (<c>OutsideTemperature</c>), for weighing that
/// efficiency against the weather. <c>ExteriorTemperatureLow</c> and <c>ExteriorTemperatureHigh</c>
/// are the coldest and the warmest of those readings, and <c>InteriorTemperatureHigh</c> the warmest
/// the cabin got, for the temperature history.
/// <c>BatteryVoltageLow</c> is the 12 V battery's lowest reading of the day with the engine off,
/// in volts: its health. While the car drives, its DC-DC converter holds the 12 V battery near
/// 14 V whatever state it is in, so those readings are left out (charging only lifts it, so a
/// lowest reading leaves those out by itself). Null for a day the car reported none parked.
/// </summary>
public sealed record DailyStat(
    DateOnly Date,
    double? EvSocPercent,
    double? FuelLevelPercent,
    double? TyrePressureFrontLeft,
    double? TyrePressureFrontRight,
    double? TyrePressureRearLeft,
    double? TyrePressureRearRight,
    double? BatteryVoltageLow,
    double? CounterTotal,
    double? SinceChargeTotal = null,
    bool CounterUnbacked = false,
    double? DistanceKm = null,
    double? ExteriorTemperature = null,
    bool EnergyUnknown = false,
    double? ExteriorTemperatureLow = null,
    double? ExteriorTemperatureHigh = null,
    double? InteriorTemperatureHigh = null);
