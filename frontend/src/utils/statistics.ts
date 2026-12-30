import type { DailyStat, TripSummary } from '@/services/vehicleApi'
import { localDateKey } from '@/utils/dates'
import {
  addCounterOverDistance,
  counterOverDistance,
  dailyCounterTotal,
  type CounterOverDistance,
  type CounterScale,
} from '@/utils/energy'
import { DAY_MONTH } from '@/utils/format'
import { parseLocalDate } from '@/utils/period'
import type { StatsGrouping } from '@/utils/statsPeriod'

/**
 * The trip figures the statistics page shows, read from trip summaries rather than from every
 * fix of the period. Each returns null when there are no trips to say anything about.
 */

export interface MapSpot {
  lat: number
  lng: number
}

/** Kilometres driven over all trips, unrounded: the unit formatter rounds once, in its own unit. */
export function totalDistanceKm(trips: readonly TripSummary[]): number | null {
  if (trips.length === 0) return null
  return trips.reduce((sum, trip) => sum + trip.distanceKm, 0)
}

/**
 * Kilometres the car counted over these days off its distance-of-the-day counter, or null when it
 * reported none. A trip is drawn from fixes minutes apart and cuts the corners between them, so
 * the car's own count is the fuller figure, and the one its energy counter pairs with.
 */
export function countedDistanceKm(stats: readonly DailyStat[]): number | null {
  const counted = stats.map((s) => s.distanceKm).filter((km): km is number => km !== null)
  return counted.length ? counted.reduce((sum, km) => sum + km, 0) : null
}

/**
 * Whether what a day of driving used is not known, as when a charge hid part of it, so that a total
 * over these days falls short of the distance beside it. Only for a car whose use GarageStack works
 * out: the total of a car that counts is its own.
 */
export function missesDriving(stats: readonly DailyStat[]): boolean {
  return stats.some((day) => day.energyUnknown === true)
}

/** The distance over a period: the car's own count where it keeps one, its trips' otherwise. */
export function periodDistanceKm(
  stats: readonly DailyStat[],
  trips: readonly TripSummary[],
): number | null {
  return countedDistanceKm(stats) ?? totalDistanceKm(trips)
}

export function averageTripKm(trips: readonly TripSummary[]): number | null {
  const total = totalDistanceKm(trips)
  return total === null ? null : total / trips.length
}

/** The local hour (0 to 23) most trips started in. On a tie, the hour an earlier trip started in wins. */
export function peakDriveHour(trips: readonly TripSummary[]): number | null {
  if (trips.length === 0) return null
  const counts = new Map<number, number>()
  for (const trip of trips) {
    const hour = new Date(trip.startedAt).getHours()
    counts.set(hour, (counts.get(hour) ?? 0) + 1)
  }
  let bestHour = 0
  let bestCount = 0
  for (const [hour, count] of counts) {
    if (count > bestCount) {
      bestHour = hour
      bestCount = count
    }
  }
  return bestHour
}

/**
 * Where the trips ended, one entry per spot: ends that agree to three decimals (about 100 m) are
 * the same place visited again.
 */
export function parkingSpots(trips: readonly TripSummary[]): MapSpot[] {
  const spots = new Map<string, MapSpot>()
  for (const trip of trips) {
    if (trip.endLatitude === null || trip.endLongitude === null) continue
    const key = `${trip.endLatitude.toFixed(3)},${trip.endLongitude.toFixed(3)}`
    if (!spots.has(key)) spots.set(key, { lat: trip.endLatitude, lng: trip.endLongitude })
  }
  return [...spots.values()]
}

/**
 * The average speed while moving over every trip, each weighed by how many readings its own
 * average covers, which equals the mean of all those readings together.
 */
export function averageMovingSpeedKmh(trips: readonly TripSummary[]): number | null {
  let weighted = 0
  let samples = 0
  for (const trip of trips) {
    if (trip.avgMovingSpeedKmh === null || trip.movingSpeedSamples === 0) continue
    weighted += trip.avgMovingSpeedKmh * trip.movingSpeedSamples
    samples += trip.movingSpeedSamples
  }
  return samples > 0 ? weighted / samples : null
}

/** Whether any trip reported a speed at all, which is what makes a speed figure worth showing. */
export function hasSpeedReadings(trips: readonly TripSummary[]): boolean {
  return trips.some((trip) => trip.maxSpeedKmh !== null)
}

// ── Days, weeks and months ──────────────────────────────────────────────────

/** The days a chart point stands for: one day, a week from Monday, or a calendar month. */
export interface StatsBucket {
  /** The day, the week's Monday or the month's first day, "YYYY-MM-DD". */
  key: string
  /** The first day of the period it covers: a week cut off by the period starts on that day. */
  start: Date
  days: DailyStat[]
}

function bucketStart(day: Date, grouping: StatsGrouping): Date {
  if (grouping === 'month') return new Date(day.getFullYear(), day.getMonth(), 1)
  if (grouping === 'week') {
    // Weeks start on Monday, as ISO weeks do.
    const sinceMonday = (day.getDay() + 6) % 7
    return new Date(day.getFullYear(), day.getMonth(), day.getDate() - sinceMonday)
  }
  return day
}

/** The period's days in chart points, oldest first. The API sends every day, so none is missing. */
export function bucketDays(stats: readonly DailyStat[], grouping: StatsGrouping): StatsBucket[] {
  const buckets = new Map<string, StatsBucket>()
  for (const stat of stats) {
    const day = parseLocalDate(stat.date)
    if (!day) continue
    const key = localDateKey(bucketStart(day, grouping))
    const bucket = buckets.get(key)
    if (bucket) bucket.days.push(stat)
    else buckets.set(key, { key, start: day, days: [stat] })
  }
  return [...buckets.values()]
}

function average(values: readonly (number | null)[]): number | null {
  const valid = values.filter((v): v is number => v !== null)
  if (!valid.length) return null
  return valid.reduce((sum, v) => sum + v, 0) / valid.length
}

/** Each point's average of a daily average, null for a point without any. */
export function bucketAverages(
  buckets: readonly StatsBucket[],
  read: (day: DailyStat) => number | null,
): (number | null)[] {
  return buckets.map((bucket) => average(bucket.days.map(read)))
}

/** Each point's lowest of a daily lowest, null for a point without any. */
export function bucketLowest(
  buckets: readonly StatsBucket[],
  read: (day: DailyStat) => number | null,
): (number | null)[] {
  return buckets.map((bucket) => {
    const values = bucket.days.map(read).filter((v): v is number => v !== null)
    return values.length ? Math.min(...values) : null
  })
}

/** Each point's highest of a daily highest, null for a point without any. */
export function bucketHighest(
  buckets: readonly StatsBucket[],
  read: (day: DailyStat) => number | null,
): (number | null)[] {
  return bucketLowest(buckets, (day) => negated(read(day))).map(negated)
}

function negated(value: number | null): number | null {
  return value === null ? null : -value
}

/** A day of the period and what was read off it. */
export interface DayReading {
  date: string
  value: number
}

/** The first day with the lowest of a daily reading, null when no day has one. */
export function lowestDay(
  stats: readonly DailyStat[],
  read: (day: DailyStat) => number | null,
): DayReading | null {
  let lowest: DayReading | null = null
  for (const stat of stats) {
    const value = read(stat)
    if (value !== null && (lowest === null || value < lowest.value))
      lowest = { date: stat.date, value }
  }
  return lowest
}

/** The first day with the highest of a daily reading, null when no day has one. */
export function highestDay(
  stats: readonly DailyStat[],
  read: (day: DailyStat) => number | null,
): DayReading | null {
  const day = lowestDay(stats, (stat) => negated(read(stat)))
  return day && { date: day.date, value: -day.value }
}

/** Each point's sum of a daily total, null for a point without any. */
export function bucketTotals(
  buckets: readonly StatsBucket[],
  read: (day: DailyStat) => number | null,
): (number | null)[] {
  return buckets.map((bucket) => {
    const values = bucket.days.map(read).filter((v): v is number => v !== null)
    return values.length ? values.reduce((sum, v) => sum + v, 0) : null
  })
}

/**
 * How a chart's axis names its points: a day or a week by its first day ("10 Sep"), a month by
 * its name. The year is added only when the period runs into another one, where two "3 Jan" ticks
 * a year apart would read the same.
 */
export function bucketTickFormat(
  buckets: readonly StatsBucket[],
  grouping: StatsGrouping,
): Intl.DateTimeFormatOptions {
  const firstYear = buckets[0]?.start.getFullYear()
  const lastYear = buckets[buckets.length - 1]?.start.getFullYear()
  const year = firstYear === lastYear ? {} : { year: 'numeric' as const }
  return grouping === 'month' ? { month: 'short', ...year } : { ...DAY_MONTH, ...year }
}

/** Whether the car reported anything at all in the period. */
export function hasDailyReadings(stats: readonly DailyStat[]): boolean {
  return stats.some(
    (s) =>
      s.evSocPercent !== null ||
      s.fuelLevelPercent !== null ||
      s.batteryVoltageLow !== null ||
      s.counterTotal !== null ||
      s.tyrePressureFrontLeft !== null,
  )
}

export function roundTo2(value: number): number {
  return Math.round(value * 100) / 100
}

// A day's lowest moves a tenth of a volt either way with the night's cold, so the trend weighs up
// to a week of days at each end of the period rather than a single day.
const BATTERY_TREND_DAYS = 7

function batteryLows(stats: readonly DailyStat[]): number[] {
  return stats.map((s) => s.batteryVoltageLow).filter((v): v is number => v !== null)
}

/**
 * How far the 12 V battery's resting voltage moved over the period: the average daily lowest of its
 * last days with one against that of its first, up to a week at each end (half the days, for a
 * shorter period), in volts to two decimals. Null with fewer than two such days.
 */
export function batteryVoltageChange(stats: readonly DailyStat[]): number | null {
  const lows = batteryLows(stats)
  if (lows.length < 2) return null
  const days = Math.min(BATTERY_TREND_DAYS, Math.floor(lows.length / 2))
  return roundTo2(average(lows.slice(-days))! - average(lows.slice(0, days))!)
}

/** The period's lowest resting voltage of the 12 V battery and its day, null without any. */
export function lowestBatteryDay(
  stats: readonly DailyStat[],
): { volts: number; date: string } | null {
  const day = lowestDay(stats, (stat) => stat.batteryVoltageLow)
  return day && { volts: day.value, date: day.date }
}

/** How many days of the period the 12 V battery rested below `volts`. */
export function batteryDaysBelow(stats: readonly DailyStat[], volts: number): number {
  return batteryLows(stats).filter((low) => low < volts).length
}

/** The energy (or fuel) counter's total over the period, in its own unit, or null without any. */
export function periodCounterTotal(
  stats: readonly DailyStat[],
  scale: CounterScale,
): number | null {
  const totals = stats
    .map((stat) => dailyCounterTotal(stat, scale))
    .filter((total): total is number => total !== null)
  return totals.length ? totals.reduce((sum, total) => sum + total, 0) : null
}

// ── Per month ───────────────────────────────────────────────────────────────

export interface MonthTotal {
  /** The month, "YYYY-MM". */
  key: string
  start: Date
  trips: number
  /** What the car counted over the month, or its trips' distance when it counted nothing. */
  distanceKm: number
  /** The energy counter's total over the month, in its own unit; null when it reported none. */
  counterTotal: number | null
  /** A day with driving had no figure of what it used, so the total falls short of the distance. */
  counterPartial: boolean
  /** The counter over the month's days that also counted a distance, for its efficiency. */
  used: CounterOverDistance | null
}

function monthKey(date: Date): string {
  return localDateKey(date).slice(0, 7)
}

/** Every month the period touches, oldest first, with its trips, distance and counter total. */
export function monthlyTotals(
  trips: readonly TripSummary[],
  stats: readonly DailyStat[],
  first: Date,
  last: Date,
  scale: CounterScale,
): MonthTotal[] {
  const months = new Map<string, MonthTotal>()
  for (
    let month = new Date(first.getFullYear(), first.getMonth(), 1);
    month <= last;
    month = new Date(month.getFullYear(), month.getMonth() + 1, 1)
  ) {
    months.set(monthKey(month), {
      key: monthKey(month),
      start: month,
      trips: 0,
      distanceKm: 0,
      counterTotal: null,
      counterPartial: false,
      used: null,
    })
  }

  const tripsOf = new Map<string, TripSummary[]>()
  for (const trip of trips) {
    const key = monthKey(new Date(trip.startedAt))
    if (months.has(key)) tripsOf.set(key, [...(tripsOf.get(key) ?? []), trip])
  }

  const daysOf = new Map<string, DailyStat[]>()
  for (const stat of stats) {
    const month = months.get(stat.date.slice(0, 7))
    if (!month) continue
    daysOf.set(month.key, [...(daysOf.get(month.key) ?? []), stat])
    const total = dailyCounterTotal(stat, scale)
    if (total !== null) month.counterTotal = (month.counterTotal ?? 0) + total
    month.counterPartial ||= missesDriving([stat])
    month.used = addCounterOverDistance(month.used, counterOverDistance([stat], scale))
  }

  for (const month of months.values()) {
    const monthTrips = tripsOf.get(month.key) ?? []
    month.trips = monthTrips.length
    month.distanceKm = periodDistanceKm(daysOf.get(month.key) ?? [], monthTrips) ?? 0
  }

  return [...months.values()]
}

/**
 * Widens a range outward to round numbers, stepping by half its order of magnitude: 1.5 to 3.5
 * bar stays as it is, and the same range reads 20 to 55 psi or 150 to 350 kPa rather than
 * starting the axis at 21.76.
 */
export function roundedRange(min: number, max: number): { min: number; max: number } {
  const step = 10 ** Math.floor(Math.log10(max - min)) / 2
  return { min: Math.floor(min / step) * step, max: Math.ceil(max / step) * step }
}

/** How wide a band of outside temperatures is, in degrees Celsius. */
export const TEMPERATURE_BAND_C = 5

/** The days of a period whose mean outside temperature fell in one band, and what they used. */
export interface TemperatureBand {
  /** The band's lower bound in degrees Celsius; it runs up to `fromC + TEMPERATURE_BAND_C`. */
  fromC: number
  /** The energy (or fuel) counter's total and the distance over those days. */
  used: CounterOverDistance
  days: number
}

/**
 * The period's days by their mean outside temperature, five degrees to a band, coldest first,
 * each with what its days used over the distance they counted: how much more the car takes in
 * winter. A day without a temperature, or without both counters, is left out; a band only shows
 * once it holds a day.
 */
export function temperatureBands(
  stats: readonly DailyStat[],
  scale: CounterScale,
): TemperatureBand[] {
  const bands = new Map<number, TemperatureBand>()
  for (const day of stats) {
    const temperature = day.exteriorTemperature ?? null
    const counter = dailyCounterTotal(day, scale)
    if (temperature === null || counter === null || day.distanceKm === null) continue
    const fromC = Math.floor(temperature / TEMPERATURE_BAND_C) * TEMPERATURE_BAND_C
    const band = bands.get(fromC)
    const used = { counter, distanceKm: day.distanceKm }
    if (band) {
      band.used = addCounterOverDistance(band.used, used)!
      band.days += 1
    } else bands.set(fromC, { fromC, used, days: 1 })
  }
  return [...bands.values()].sort((a, b) => a.fromC - b.fromC)
}
