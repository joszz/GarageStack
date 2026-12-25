import type { DailyStat, TelemetrySnapshot, VehicleType } from '@/services/vehicleApi'
import type { Quantity } from '@/utils/units'
import { localDateKey } from '@/utils/dates'

// The gateway publishes powerUsageOfDay and powerUsageSinceLastCharge on the same topics for
// every drivetrain, but they do not measure the same thing on every drivetrain. A car with a
// traction battery reports electrical energy in kWh. A plain hybrid has no such counter, so the
// trip computer puts its fuel total there instead, in hundredths of a litre: read as kWh that
// turns a 59 km day into "394 kWh". Every calculation on those counters goes through this file,
// so which unit applies is decided in one place.
//
// The hundredths-of-a-litre scale is measured, not guessed. Regressing the counter against the
// fuel gauge within each tank over 90 days of an MG HS Hybrid+ (20 tanks, r2 0.94 to 0.997)
// implies a 54.7 L tank against the 55 L the car actually has.

export type EnergyUnit = 'kwh' | 'litres'

/** Hundredths of a litre per litre, the scale a hybrid reports its fuel total in. */
const COUNTER_UNITS_PER_LITRE = 100

/**
 * What the energy counters measure on this drivetrain. Only a plain hybrid reports fuel: a BEV
 * and a PHEV both cycle a traction battery the counter can describe in kWh.
 */
export function energyUnit(vehicleType: VehicleType): EnergyUnit {
  return vehicleType === 'hev' ? 'litres' : 'kwh'
}

// The kWh counters come on the same assumed pack as drivetrain/totalBatteryCapacity: the gateway
// multiplies powerUsageOfDay, powerUsageSinceLastCharge and lastChargeEndingPower by the same
// real-over-reported factor as the capacity, and that factor is 1 on any car whose pack it does not
// know. On a plug-in hybrid MG reports a nominal 72.5 kWh, so a 23 kWh pack's counters read about
// three times too high (issue #570: 68.8 "kWh" on a day that emptied the battery once). The same
// rule as `hvBatteryReading` applies: a configured capacity rescales them, only a BEV is taken at
// the gateway's word, and any other car's counters show no kWh at all rather than wrong ones.

/** How to read the energy counters on this car. */
export interface CounterScale {
  unit: EnergyUnit
  /**
   * What a counter is multiplied by to give the unit's figure, or null when the deployment cannot
   * know it. Always 1 for fuel, which `litres` turns from hundredths into litres.
   */
  factor: number | null
}

export function counterScale(
  vehicleType: VehicleType,
  configuredCapacityKwh: number | null,
  reportedCapacityKwh: number | null,
): CounterScale {
  const unit = energyUnit(vehicleType)
  if (unit === 'litres') return { unit, factor: 1 }
  if (configuredCapacityKwh !== null)
    return {
      unit,
      factor:
        reportedCapacityKwh !== null && reportedCapacityKwh > 0
          ? configuredCapacityKwh / reportedCapacityKwh
          : null,
    }
  return { unit, factor: trustsReportedKwh(vehicleType) ? 1 : null }
}

/** A counter reading in the unit its scale gives, or null when it cannot be read. */
export function scaledCounter(counter: number | null, scale: CounterScale): number | null {
  return counter === null || scale.factor === null ? null : counter * scale.factor
}

// Not every plug-in car keeps its day counter straight. An MG ZS EV (issue #551) adds 33 to 35 kWh
// to it at some polls while parked, so a 4 km day read 134 kWh. Its since-last-charge counter
// comes out of the same charge status message and matches the state of charge drop to the
// hundredth, so that counter is what the day counter is checked against: the API does it per day
// over every reading (DailyStatsBuilder), and todaysEnergyKwh below takes that day's answer for
// today, with a check on the live reading alone until it has arrived.

// Today's use is part of what left the battery since its last charge. The factor leaves room for
// regeneration, which the since-last-charge counter takes back off and a day counter may not, and
// the margin for rounding. The API's per-day check uses the same two numbers.
const SINCE_CHARGE_FACTOR = 1.5
const SINCE_CHARGE_MARGIN_KWH = 1

// A charge this recent may have happened today, after which today's use can exceed what the
// since-last-charge counter has counted.
const RECENT_CHARGE_MS = 24 * 60 * 60 * 1000

/**
 * A day's total from the statistics, in the counter's own unit, scaled to the car's real pack. On
 * a car that plugs in, the day counter gives way to the since-last-charge counter on a day the API
 * found it rising past it.
 */
export function dailyCounterTotal(
  day: Pick<DailyStat, 'counterTotal' | 'sinceChargeTotal' | 'counterUnbacked'>,
  scale: CounterScale,
): number | null {
  return scaledCounter(
    scale.unit === 'kwh' && day.counterUnbacked ? day.sinceChargeTotal : day.counterTotal,
    scale,
  )
}

/** The statistics row for today that the dashboard reads alongside the live status. */
export type TodayStat = Pick<DailyStat, 'date' | 'sinceChargeTotal' | 'counterUnbacked'>

/**
 * Today's energy in kWh. When the API found today's day counter rising past the since-last-charge
 * counter, that day's since-last-charge total, which is the figure the statistics page shows for
 * today too. Otherwise the live day counter, unless it alone holds more than had left the battery
 * since the last charge (null then): that covers a jump in a reading the API has not read yet.
 * Without a since-last-charge reading, or after a charge that may have been today, the live
 * reading has nothing to be checked against and stands. Scaled to the car's real pack.
 */
export function todaysEnergyKwh(
  status: Pick<
    TelemetrySnapshot,
    | 'powerUsageOfDay'
    | 'powerUsageOfDayCalculated'
    | 'powerUsageSinceLastCharge'
    | 'powerUsageSinceLastChargeCalculated'
    | 'isCharging'
    | 'chargingLastEndAt'
  >,
  todayStat: TodayStat | null,
  scale: CounterScale,
  now: number = Date.now(),
): number | null {
  return scaledCounter(checkedDayCounter(status, todayStat, now), scale)
}

// Both counters come on the same assumed pack, so they are compared before scaling.
function checkedDayCounter(
  status: Pick<
    TelemetrySnapshot,
    | 'powerUsageOfDay'
    | 'powerUsageOfDayCalculated'
    | 'powerUsageSinceLastCharge'
    | 'powerUsageSinceLastChargeCalculated'
    | 'isCharging'
    | 'chargingLastEndAt'
  >,
  todayStat: TodayStat | null,
  now: number,
): number | null {
  // Read off the battery itself, charges left out: there is no counter to doubt.
  if (status.powerUsageOfDayCalculated === true) return status.powerUsageOfDay
  if (todayStat?.counterUnbacked && todayStat.date === localDateKey(new Date(now)))
    return todayStat.sinceChargeTotal
  const today = status.powerUsageOfDay
  // Only the car's own counter can doubt the car's own counter: one worked out starts at a charge
  // the car may not date, which could have been today.
  const sinceCharge =
    status.powerUsageSinceLastChargeCalculated === true ? null : status.powerUsageSinceLastCharge
  if (today === null || sinceCharge === null || status.isCharging) return today
  const lastEnd = status.chargingLastEndAt ? Date.parse(status.chargingLastEndAt) : NaN
  if (now - lastEnd < RECENT_CHARGE_MS) return today
  return today > sinceCharge * SINCE_CHARGE_FACTOR + SINCE_CHARGE_MARGIN_KWH ? null : today
}

export function whPerKm(energyKwh: number | null, distanceKm: number | null): number | null {
  if (energyKwh === null || distanceKm === null || distanceKm <= 0) return null
  return (energyKwh * 1000) / distanceKm
}

/**
 * Below this distance an efficiency is mostly rounding: some cars count their day's distance in
 * whole kilometres (the ZS EV in issue #551 does), so a 4 km day could be anything from 4 to 5.
 */
export const MIN_EFFICIENCY_DISTANCE_KM = 5

/** What the energy counter counted, in its own unit, over the days that also counted a distance. */
export interface CounterOverDistance {
  counter: number
  distanceKm: number
}

/**
 * The energy (or fuel) counter's total and the distance counter's total over the days that report
 * both, so the two always describe the same driving. A day the car stood still still counts, at
 * 0 km: what the battery lost while parked is part of what the car used. Null without such a day.
 */
export function counterOverDistance(
  days: readonly Pick<
    DailyStat,
    'counterTotal' | 'sinceChargeTotal' | 'counterUnbacked' | 'distanceKm'
  >[],
  scale: CounterScale,
): CounterOverDistance | null {
  let paired: CounterOverDistance | null = null
  for (const day of days) {
    const counter = dailyCounterTotal(day, scale)
    if (counter === null || day.distanceKm === null) continue
    paired = addCounterOverDistance(paired, { counter, distanceKm: day.distanceKm })
  }
  return paired
}

/** An efficiency in the API's metric unit, with the quantity that unit belongs to. */
export interface Efficiency {
  quantity: Extract<Quantity, 'energyPerDistance' | 'fuelConsumption'>
  /** Wh/km on a plug-in car, L/100 km on a hybrid. */
  metric: number
}

/**
 * How much the car used per distance: Wh/km off a plug-in car's energy counter, L/100 km off a
 * hybrid's fuel counter. Null without data, or over too short a distance to mean anything.
 */
export function efficiency(used: CounterOverDistance | null, unit: EnergyUnit): Efficiency | null {
  if (!used || used.distanceKm < MIN_EFFICIENCY_DISTANCE_KM) return null
  const metric =
    unit === 'litres'
      ? litresPer100Km(used.counter, used.distanceKm)
      : whPerKm(used.counter, used.distanceKm)
  if (metric === null) return null
  return { quantity: unit === 'litres' ? 'fuelConsumption' : 'energyPerDistance', metric }
}

/** Two stretches of driving as one, or whichever of them there is. */
export function addCounterOverDistance(
  a: CounterOverDistance | null,
  b: CounterOverDistance | null,
): CounterOverDistance | null {
  if (!a || !b) return a ?? b
  return { counter: a.counter + b.counter, distanceKm: a.distanceKm + b.distanceKm }
}

/** Litres burned, from a hybrid's fuel counter. */
export function litres(counter: number | null): number | null {
  return counter === null ? null : counter / COUNTER_UNITS_PER_LITRE
}

/** Fuel consumption in L/100 km, from a hybrid's fuel counter over the distance it covers. */
export function litresPer100Km(counter: number | null, distanceKm: number | null): number | null {
  const used = litres(counter)
  if (used === null || distanceKm === null || distanceKm <= 0) return null
  return (used / distanceKm) * 100
}

/**
 * The high-voltage battery as it should be shown, given what the deployment knows about the car.
 *
 * MG's API scales the BMS percentage by a nominal 72.5 kWh pack. The gateway replaces that with
 * the real size only for the BEV series it has a table entry for (MG4, MG5, ZS EV and a few
 * more) and passes 72.5 through for everything else. On a plain hybrid that is off by a factor
 * of forty (an MG HS Hybrid+ carries 1.83 kWh), and on a plug-in hybrid by a factor of three or
 * more (issue #571: a PHEV with a pack of about 23 kWh). So a configured capacity always wins,
 * only a BEV falls back to the gateway's figure, and any other car shows percentages only rather
 * than a confident wrong number of kWh.
 */
export interface HvBatteryReading {
  socPercent: number | null
  storedKwh: number | null
  capacityKwh: number | null
}

/**
 * Whether the gateway's kWh figures can be shown without a configured capacity: only on a BEV, the
 * one drivetrain whose pack the gateway may know (see `hvBatteryReading`).
 */
export function trustsReportedKwh(vehicleType: VehicleType): boolean {
  return vehicleType === 'bev'
}

export function hvBatteryReading(
  status: Pick<TelemetrySnapshot, 'evSocPercent' | 'hvSocKwh' | 'hvTotalCapacityKwh'>,
  vehicleType: VehicleType,
  configuredCapacityKwh: number | null,
): HvBatteryReading {
  const reported = status.hvTotalCapacityKwh
  const capacityKwh = configuredCapacityKwh ?? (trustsReportedKwh(vehicleType) ? reported : null)

  // drivetrain/soc is the BMS reading itself. The ratio behind it is the fallback for a car that
  // publishes only the derived pair, and survives rescaling because both sides carry the same
  // assumed capacity.
  const socPercent =
    status.evSocPercent ??
    (status.hvSocKwh !== null && reported !== null && reported > 0
      ? (status.hvSocKwh / reported) * 100
      : null)

  return {
    socPercent,
    storedKwh:
      capacityKwh !== null && socPercent !== null ? (capacityKwh * socPercent) / 100 : null,
    capacityKwh,
  }
}

/**
 * The energy in the battery at a reading, in kWh, or null when the deployment cannot know it: the
 * same rule as `hvBatteryReading`, for a reading that carries drivetrain/soc_kwh.
 */
export function trustedBatteryKwh(
  socPercent: number | null,
  reportedKwh: number | null,
  vehicleType: VehicleType,
  configuredCapacityKwh: number | null,
): number | null {
  if (configuredCapacityKwh !== null)
    return socPercent === null ? null : (configuredCapacityKwh * socPercent) / 100
  return trustsReportedKwh(vehicleType) ? reportedKwh : null
}

/**
 * The battery level the last charge ended at, as a percentage.
 *
 * The gateway publishes lastChargeEndingPower in kWh on the same assumed capacity as
 * totalBatteryCapacity (MG's nominal 72.5 kWh unless it knows the series), so their ratio is the
 * BMS percentage on every car, whatever its real pack size (issue #573: 72.4 of 72.5 kWh is a
 * full battery, not 72.4%). Without the capacity there is no percentage to give.
 */
export function chargeEndPercent(
  status: Pick<TelemetrySnapshot, 'lastChargeEndingPower' | 'hvTotalCapacityKwh'>,
): number | null {
  const ended = status.lastChargeEndingPower
  const capacity = status.hvTotalCapacityKwh
  if (ended === null || capacity === null || capacity <= 0) return null
  return Math.min(100, Math.max(0, (ended / capacity) * 100))
}

/**
 * The onboard charger's power, from the two figures the gateway publishes.
 *
 * The gateway works out a single-phase and a three-phase figure from the same charger voltage and
 * current, and the car does not say which kind of connection it is on. Both cannot be right: on a
 * single-phase charger the three-phase figure reads about 58% of the truth, on a three-phase one the
 * single-phase figure reads 1.7 times it (issue #570: 2.5 against 4.3 kW while the battery took
 * 4.0). The battery's own charging power settles it, since what goes in at the plug only differs
 * from it by the charger's losses. Without it the three-phase figure is shown, as before.
 */
export function chargerPowerKw(
  singlePhaseKw: number | null,
  threePhaseKw: number | null,
  hvPowerKw: number | null,
): number | null {
  if (singlePhaseKw === null || threePhaseKw === null || hvPowerKw === null || hvPowerKw === 0)
    return threePhaseKw ?? singlePhaseKw
  const battery = Math.abs(hvPowerKw)
  return Math.abs(singlePhaseKw - battery) < Math.abs(threePhaseKw - battery)
    ? singlePhaseKw
    : threePhaseKw
}

/**
 * The power going into the car while it charges, as the server's `ChargerPower` works it out: the
 * onboard charger's figure, or the battery's own power when the onboard charger reads nothing. A DC
 * charge bypasses the onboard charger, which then reads zero.
 */
export function chargingPowerKw(
  singlePhaseKw: number | null,
  threePhaseKw: number | null,
  hvPowerKw: number | null,
): number | null {
  const onboard = chargerPowerKw(singlePhaseKw, threePhaseKw, hvPowerKw)
  if (onboard !== null && onboard > 0) return onboard
  return hvPowerKw !== null && Number.isFinite(hvPowerKw) && hvPowerKw !== 0
    ? Math.abs(hvPowerKw)
    : onboard
}
