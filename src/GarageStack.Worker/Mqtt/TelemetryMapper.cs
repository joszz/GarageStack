using System.Globalization;
using System.Text.Json;
using GarageStack.Core.Models;

namespace GarageStack.Worker.Mqtt;

// Maps saic-mqtt-gateway MQTT subtopics onto TelemetrySnapshot fields. Several fields below
// accept more than one subtopic name (e.g. FuelLevelPercent from both "drivetrain/fossilFuel/
// percentage" and "drivetrain/fuelLevel"). Checked against the pinned gateway version's own
// topic list (src/mqtt_topics.py in SAIC-iSmart-API/saic-python-mqtt-gateway): in every such
// case, exactly one of the aliases matches a topic the current gateway actually publishes, and
// the other(s) do not appear in it at all - e.g. "doors/boot"/"doors/bonnet" are current,
// "doors/trunk"/"doors/hood" are not. These are compatibility names for an older gateway
// version or a differently-configured/forked one, not topics the current gateway emits
// alongside its canonical name. Safe to drop an alias only after confirming no supported
// gateway version still uses it.
/// <summary>What became of a message: stored, a topic the mapper does not know, or a known topic whose payload could not be read.</summary>
public enum TelemetryMapping
{
    Mapped,
    UnknownTopic,
    MalformedPayload,
}

public static class TelemetryMapper
{
    /// <returns>true if the subtopic was recognised and a field was set; false for metadata/unknown topics and unreadable payloads.</returns>
    public static bool ApplyMessage(TelemetrySnapshot snapshot, string subtopic, string payload) =>
        Map(snapshot, subtopic, payload) == TelemetryMapping.Mapped;

    /// <summary>Applies the message to <paramref name="snapshot"/> and says what became of it.</summary>
    public static TelemetryMapping Map(TelemetrySnapshot snapshot, string subtopic, string payload)
    {
        if (!double.TryParse(payload, NumberStyles.Any, CultureInfo.InvariantCulture, out var numeric))
            numeric = double.NaN;

        bool? asBool = payload switch
        {
            "true" or "True" or "1" or "on" or "open" or "unlocked" or "front" or "blowingonly" or "online" => true,
            "false" or "False" or "0" or "off" or "closed" or "locked" or "offline" => false,
            _ => null
        };

        // Each Apply* method returns null when the subtopic isn't part of its domain (try the next
        // one), or a final true/false when it is (recognised-and-mapped, or a malformed JSON payload).
        return (ApplyDrivetrainBasics(snapshot, subtopic, numeric, asBool)
            ?? ApplyDoors(snapshot, subtopic, asBool)
            ?? ApplyWindows(snapshot, subtopic, asBool)
            ?? ApplyLocation(snapshot, subtopic, payload, numeric)
            ?? ApplyClimate(snapshot, subtopic, payload, numeric, asBool)
            ?? ApplyTyres(snapshot, subtopic, numeric)
            ?? ApplyHvDrivetrainAndEfficiency(snapshot, subtopic, numeric, asBool)
            ?? ApplyLights(snapshot, subtopic, asBool)
            ?? ApplyAvailabilityAndJourney(snapshot, subtopic, payload, numeric, asBool)
            ?? ApplyChargingSession(snapshot, subtopic, payload, numeric, asBool)
            ?? ApplyObcAndBatteryHeating(snapshot, subtopic, payload, numeric, asBool)) switch
        {
            true => TelemetryMapping.Mapped,
            false => TelemetryMapping.MalformedPayload,
            null => TelemetryMapping.UnknownTopic,
        };
    }

    private static double? N(double v) => double.IsFinite(v) ? v : null;

    // Applies a compound-JSON payload (e.g. location/position, chargingSchedule) via the given
    // callback. Returns false, rather than throwing, when the payload isn't valid JSON so callers
    // can treat a malformed message the same way as any other recognised-but-bad subtopic.
    private static bool TryApplyJson(string payload, Action<JsonElement> apply)
    {
        try
        {
            using var doc = JsonDocument.Parse(payload);
            apply(doc.RootElement);
            return true;
        }
        // Not JSON at all, or JSON of another shape than the gateway sends (a string where a
        // number belongs, a missing property).
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or KeyNotFoundException)
        {
            return false;
        }
    }

    private static bool? ApplyDrivetrainBasics(TelemetrySnapshot s, string subtopic, double numeric, bool? asBool)
    {
        switch (subtopic)
        {
            // Fuel (saic-mqtt-gateway: drivetrain/fossilFuel/*)
            case "drivetrain/fossilFuel/percentage":
            case "drivetrain/fuelLevel":
            case "drivetrain/fuelLevelPercent":
                s.FuelLevelPercent = N(numeric);
                return true;

            case "drivetrain/fossilFuel/range":
            case "drivetrain/fuelRange":
                s.FuelRangeKm = N(numeric);
                return true;

            case "drivetrain/mileage":
            case "drivetrain/odometer":
                s.OdometerKm = N(numeric);
                return true;

            case "drivetrain/running":
                s.EngineRunning = asBool;
                return true;

            case "drivetrain/speed":
            case "location/speed":
                s.Speed = N(numeric);
                return true;

            case "drivetrain/auxiliaryBatteryVoltage":
            case "12v/batteryVoltage":
            case "battery/voltage":
                s.BatteryVoltage = N(numeric);
                return true;

            // EV / PHEV
            case "drivetrain/soc":
                s.EvSocPercent = N(numeric);
                return true;

            // Two topics carry the electric range. drivetrain/range is what the gateway's Home
            // Assistant discovery calls "Range", read from the car's fuelRangeElec, and is only
            // sent when that holds 1 or more: a car that leaves it at 0 (some plug-in hybrids)
            // never sends it, and an emptied battery keeps the last value it did send.
            // drivetrain/hybrid_electrical_range is the BMS's own estimate (bmsEstdElecRng, in km,
            // 0 included). The gateway publishes it with the charge status, before drivetrain/range
            // in the same poll, so both land in one merged row and drivetrain/range overwrites it
            // on a car that sends both. On a car that only sends the BMS estimate, that is the range;
            // on some (the 2025 HS, #570) it is the rated range, which RatedElectricRange tells.
            case "drivetrain/range":
            case "drivetrain/hybrid_electrical_range":
                s.ElectricRangeKm = N(numeric);
                return true;

            case "drivetrain/charging":
                s.IsCharging = asBool;
                return true;

            default:
                return null;
        }
    }

    private static bool? ApplyDoors(TelemetrySnapshot s, string subtopic, bool? asBool)
    {
        switch (subtopic)
        {
            case "doors/locked":
                s.IsLocked = asBool;
                return true;
            case "doors/driver":
                s.DriverDoorOpen = asBool;
                return true;
            case "doors/passenger":
                s.PassengerDoorOpen = asBool;
                return true;
            case "doors/rearLeft":
                s.RearLeftDoorOpen = asBool;
                return true;
            case "doors/rearRight":
                s.RearRightDoorOpen = asBool;
                return true;
            case "doors/boot":
            case "doors/trunk":
                s.TrunkOpen = asBool;
                return true;
            case "doors/bonnet":
            case "doors/hood":
                s.BonnetOpen = asBool;
                return true;

            default:
                return null;
        }
    }

    private static bool? ApplyWindows(TelemetrySnapshot s, string subtopic, bool? asBool)
    {
        switch (subtopic)
        {
            case "windows/driver":
                s.DriverWindowOpen = asBool;
                return true;
            case "windows/passenger":
                s.PassengerWindowOpen = asBool;
                return true;
            case "windows/rearLeft":
                s.RearLeftWindowOpen = asBool;
                return true;
            case "windows/rearRight":
                s.RearRightWindowOpen = asBool;
                return true;
            case "windows/sunRoof":
                s.SunRoofOpen = asBool;
                return true;

            default:
                return null;
        }
    }

    private static bool? ApplyLocation(TelemetrySnapshot s, string subtopic, string payload, double numeric)
    {
        switch (subtopic)
        {
            // Gateway publishes a compound JSON object, not separate topics
            case "location/position":
                return TryApplyJson(payload, root =>
                {
                    if (root.TryGetProperty("latitude", out var lat) && lat.TryGetDouble(out var latVal))
                        s.Latitude = N(latVal);
                    if (root.TryGetProperty("longitude", out var lon) && lon.TryGetDouble(out var lonVal))
                        s.Longitude = N(lonVal);
                });

            case "location/latitude":
                s.Latitude = N(numeric);
                return true;
            case "location/longitude":
                s.Longitude = N(numeric);
                return true;
            case "location/heading":
                s.Heading = N(numeric);
                return true;

            // Location extras
            case "location/elevation":
                s.Elevation = N(numeric);
                return true;

            default:
                return null;
        }
    }

    private static bool? ApplyClimate(TelemetrySnapshot s, string subtopic, string payload, double numeric, bool? asBool)
    {
        switch (subtopic)
        {
            // Only this topic names the mode; the older aliases below say on or off.
            case "climate/remoteClimateState":
                s.ClimateOn = asBool;
                s.ClimateMode = payload is "on" or "off" or "front" or "blowingonly" ? payload : null;
                return true;
            case "climate/on":
            case "climate/active":
                s.ClimateOn = asBool;
                return true;
            case "climate/interiorTemperature":
                s.InteriorTemperature = N(numeric);
                return true;
            case "climate/remoteTemperature":
                s.RemoteTemperature = N(numeric);
                return true;
            case "climate/exteriorTemperature":
                s.ExteriorTemperature = N(numeric);
                return true;

            // Climate extras
            case "climate/heatedSeatsFrontLeftLevel":
                s.HeatedSeatFrontLeft = double.IsFinite(numeric) ? (int)numeric : (int?)null;
                return true;
            case "climate/heatedSeatsFrontRightLevel":
                s.HeatedSeatFrontRight = double.IsFinite(numeric) ? (int)numeric : (int?)null;
                return true;
            case "climate/rearWindowDefrosterHeating":
                s.RearWindowDefroster = asBool;
                return true;
            // "on" or "off": the gateway turns the car's heating level into one of the two.
            case "climate/steeringWheelHeating":
                s.SteeringWheelHeating = asBool;
                return true;

            default:
                return null;
        }
    }

    private static bool? ApplyTyres(TelemetrySnapshot s, string subtopic, double numeric)
    {
        switch (subtopic)
        {
            case "tyres/frontLeftPressure":
                s.TyrePressureFrontLeft = N(numeric);
                return true;
            case "tyres/frontRightPressure":
                s.TyrePressureFrontRight = N(numeric);
                return true;
            case "tyres/rearLeftPressure":
                s.TyrePressureRearLeft = N(numeric);
                return true;
            case "tyres/rearRightPressure":
                s.TyrePressureRearRight = N(numeric);
                return true;

            default:
                return null;
        }
    }

    private static bool? ApplyHvDrivetrainAndEfficiency(TelemetrySnapshot s, string subtopic, double numeric, bool? asBool)
    {
        switch (subtopic)
        {
            // Daily efficiency stats
            case "drivetrain/mileageOfTheDay":
                s.MileageOfTheDay = N(numeric);
                return true;
            case "drivetrain/powerUsageOfDay":
                s.PowerUsageOfDay = N(numeric);
                return true;
            case "drivetrain/mileageSinceLastCharge":
                s.MileageSinceLastCharge = N(numeric);
                return true;

            // HV drivetrain
            case "drivetrain/voltage":
                s.HvVoltage = N(numeric);
                return true;
            case "drivetrain/current":
                s.HvCurrent = N(numeric);
                return true;
            case "drivetrain/power":
                s.HvPower = N(numeric);
                return true;
            case "drivetrain/soc_kwh":
                s.HvSocKwh = N(numeric);
                return true;
            case "drivetrain/totalBatteryCapacity":
                s.HvTotalCapacityKwh = N(numeric);
                return true;
            case "drivetrain/powerUsageSinceLastCharge":
                s.PowerUsageSinceLastCharge = N(numeric);
                return true;
            case "drivetrain/chargerConnected":
                s.ChargerConnected = asBool;
                return true;
            case "drivetrain/hvBatteryActive":
                s.HvBatteryActive = asBool;
                return true;

            default:
                return null;
        }
    }

    private static bool? ApplyLights(TelemetrySnapshot s, string subtopic, bool? asBool)
    {
        switch (subtopic)
        {
            case "lights/mainBeam":
                s.LightsMainBeam = asBool;
                return true;
            case "lights/dippedBeam":
                s.LightsDippedBeam = asBool;
                return true;
            case "lights/side":
                s.LightsSide = asBool;
                return true;

            default:
                return null;
        }
    }

    private static bool? ApplyAvailabilityAndJourney(TelemetrySnapshot s, string subtopic, string payload, double numeric, bool? asBool)
    {
        switch (subtopic)
        {
            // Online / availability
            case "available":
                s.IsAvailable = asBool;
                return true;

            case "refresh/lastVehicleState":
                if (DateTimeOffset.TryParse(payload, null, DateTimeStyles.RoundtripKind, out var lvs))
                    s.LastVehicleStateAt = lvs.UtcDateTime;
                return true;

            case "refresh/lastChargeState":
                if (DateTimeOffset.TryParse(payload, null, DateTimeStyles.RoundtripKind, out var lcs))
                    s.LastChargeStateAt = lcs.UtcDateTime;
                return true;

            // Active journey
            case "drivetrain/currentJourney/distance":
                s.CurrentJourneyDistance = N(numeric);
                return true;

            case "drivetrain/currentJourney":
                return TryApplyJson(payload, root =>
                {
                    if (root.TryGetProperty("distance", out var dist) && dist.TryGetDouble(out var dv))
                        s.CurrentJourneyDistance = N(dv);
                });

            default:
                return null;
        }
    }

    private static bool? ApplyChargingSession(TelemetrySnapshot s, string subtopic, string payload, double numeric, bool? asBool)
    {
        switch (subtopic)
        {
            case "drivetrain/chargingType":
                s.ChargingType = payload;
                return true;

            case "drivetrain/chargingCableLock":
                s.ChargingCableLock = asBool;
                return true;

            // In seconds: the gateway multiplies the car's minutes by 60 (its Home Assistant
            // discovery says "s"). Stored in minutes, which is what every reader shows (#570).
            case "drivetrain/remainingChargingTime":
                s.RemainingChargingTime = double.IsFinite(numeric) ? (int)Math.Round(numeric / 60) : (int?)null;
                return true;

            case "drivetrain/lastChargeEndingPower":
                s.LastChargeEndingPower = N(numeric);
                return true;

            case "drivetrain/charging/lastStart":
                // Unix epoch seconds
                if (double.IsFinite(numeric))
                    s.ChargingLastStartAt = DateTimeOffset.FromUnixTimeSeconds((long)numeric).UtcDateTime;
                return true;

            case "drivetrain/charging/lastEnd":
                // Unix epoch seconds
                if (double.IsFinite(numeric))
                    s.ChargingLastEndAt = DateTimeOffset.FromUnixTimeSeconds((long)numeric).UtcDateTime;
                return true;

            case "drivetrain/chargingStopReason":
                s.ChargingStopReason = payload;
                return true;

            case "drivetrain/socTarget":
                s.SocTargetPercent = double.IsFinite(numeric) ? (int)numeric : (int?)null;
                return true;

            case "drivetrain/chargeCurrentLimit":
                s.ChargeCurrentLimit = payload;
                return true;

            case "drivetrain/chargingSchedule":
                return TryApplyJson(payload, root =>
                {
                    if (root.TryGetProperty("mode", out var csm)) s.ChargingScheduleMode = csm.GetString();
                    if (root.TryGetProperty("startTime", out var css)) s.ChargingScheduleStartTime = css.GetString();
                    if (root.TryGetProperty("endTime", out var cse)) s.ChargingScheduleEndTime = cse.GetString();
                });

            case "bms/chargeStatus":
                s.BmsChargeStatus = payload;
                return true;

            case "ccu/onboardChargerPlugStatus":
                s.OnboardChargerPlugStatus = double.IsFinite(numeric) ? (int)numeric : (int?)null;
                return true;

            case "ccu/offboardChargerPlugStatus":
                s.OffboardChargerPlugStatus = double.IsFinite(numeric) ? (int)numeric : (int?)null;
                return true;

            default:
                return null;
        }
    }

    private static bool? ApplyObcAndBatteryHeating(TelemetrySnapshot s, string subtopic, string payload, double numeric, bool? asBool)
    {
        switch (subtopic)
        {
            // OBC (onboard charger)
            case "obc/current":
                s.ObcCurrent = N(numeric);
                return true;
            case "obc/voltage":
                s.ObcVoltage = N(numeric);
                return true;
            // In watts (the gateway's Home Assistant discovery says "W"), stored in kW (#570).
            case "obc/powerSinglePhase":
                s.ObcPowerSinglePhase = N(numeric / 1000);
                return true;
            case "obc/powerThreePhase":
                s.ObcPowerThreePhase = N(numeric / 1000);
                return true;

            // Battery heating
            case "drivetrain/batteryHeating":
                s.BatteryHeating = asBool;
                return true;

            case "drivetrain/batteryHeatingSchedule/mode":
                s.BatteryHeatingScheduleMode = payload;
                return true;

            case "drivetrain/batteryHeatingSchedule/startTime":
                s.BatteryHeatingScheduleStartTime = payload;
                return true;

            case "drivetrain/batteryHeatingSchedule":
                return TryApplyJson(payload, root =>
                {
                    if (root.TryGetProperty("mode", out var m))
                        s.BatteryHeatingScheduleMode = m.GetString();
                    if (root.TryGetProperty("startTime", out var st))
                        s.BatteryHeatingScheduleStartTime = st.GetString();
                });

            default:
                return null;
        }
    }
}
