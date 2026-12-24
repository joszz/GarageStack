import type { TripLogEntry } from '@/services/tripLogApi'
import { loggedDistanceKm } from '@/utils/tripLog'
import type { DailyStat } from '@/services/vehicleApi'
import {
  counterOverDistance,
  efficiency,
  type CounterScale,
  type Efficiency,
  type EnergyUnit,
} from '@/utils/energy'

/** One month of a year's driving: January is 0, as Date counts them. */
export interface ReviewMonth {
  month: number
  distanceKm: number
  trips: number
}

/** Where the year's trips ended most often, by the name it is known by. */
export interface ReviewDestination {
  label: string
  visits: number
}

export type Season = 'winter' | 'spring' | 'summer' | 'autumn'

export interface SeasonEfficiency {
  season: Season
  efficiency: Efficiency
}

/** What a year of trips adds up to, as the year in review shows it. */
export interface YearReview {
  year: number
  trips: number
  distanceKm: number
  drivingMinutes: number
  daysDriven: number
  /** The most days in a row the car was driven. */
  longestStreakDays: number
  longestTrip: TripLogEntry | null
  /** How far it went, as the trip log counts it. */
  longestTripKm: number
  months: ReviewMonth[]
  /** The month with the most distance, or null in a year without trips. */
  busiestMonth: number | null
  /** The weekday most trips started on, Sunday 0 as Date counts them; null without trips. */
  favouriteWeekday: number | null
  destinations: ReviewDestination[]
  /** The distance of every day of the year, 1 January first. */
  dayKm: number[]
}

/** How many destinations the review names. */
export const REVIEW_DESTINATIONS = 5

/** The first and the last moment of `year` on this device's clock, for asking the API. */
export function yearBounds(year: number): { from: Date; to: Date } {
  return { from: new Date(year, 0, 1), to: new Date(year + 1, 0, 1) }
}

// A local day as a number that counts up one a day, so a run of days is a run of numbers.
function dayNumber(date: Date): number {
  return Math.round(
    Date.UTC(date.getFullYear(), date.getMonth(), date.getDate()) / (24 * 60 * 60 * 1000),
  )
}

function longestRun(days: readonly number[]): number {
  const sorted = [...new Set(days)].sort((a, b) => a - b)
  let longest = 0
  let run = 0
  sorted.forEach((day, i) => {
    run = i > 0 && day === sorted[i - 1]! + 1 ? run + 1 : 1
    longest = Math.max(longest, run)
  })
  return longest
}

function mostCommon(counts: readonly number[]): number | null {
  let best: number | null = null
  counts.forEach((count, i) => {
    if (count > 0 && (best === null || count > counts[best]!)) best = i
  })
  return best
}

/**
 * The year in review from the trips the trip log holds for it. Hidden trips are left out, as
 * everywhere but the trip log's list of them. `destinationOf` names where a trip ended (a saved
 * place, else its town), or null for an end that has no name yet.
 */
export function reviewYear(
  entries: readonly TripLogEntry[],
  year: number,
  destinationOf: (entry: TripLogEntry) => string | null,
): YearReview {
  const months: ReviewMonth[] = Array.from({ length: 12 }, (_, month) => ({
    month,
    distanceKm: 0,
    trips: 0,
  }))
  const weekdays = Array.from({ length: 7 }, () => 0)
  const destinations = new Map<string, number>()
  const days: number[] = []
  const firstDay = dayNumber(new Date(year, 0, 1))
  const dayKm = Array.from({ length: dayNumber(new Date(year + 1, 0, 1)) - firstDay }, () => 0)
  let distanceKm = 0
  let drivingMinutes = 0
  let longestTrip: TripLogEntry | null = null
  let longestTripKm = 0
  let trips = 0

  for (const entry of entries) {
    const start = new Date(entry.startedAt)
    if (entry.isHidden || start.getFullYear() !== year) continue
    // As the trip log counts it: the odometer's distance, where the trip has it.
    const km = loggedDistanceKm(entry)
    trips++
    distanceKm += km
    drivingMinutes += Math.max(0, new Date(entry.endedAt).getTime() - start.getTime()) / 60_000
    const month = months[start.getMonth()]!
    month.distanceKm += km
    month.trips++
    weekdays[start.getDay()]!++
    days.push(dayNumber(start))
    dayKm[dayNumber(start) - firstDay]! += km
    if (!longestTrip || km > longestTripKm) {
      longestTrip = entry
      longestTripKm = km
    }
    const destination = destinationOf(entry)
    if (destination) destinations.set(destination, (destinations.get(destination) ?? 0) + 1)
  }

  return {
    year,
    trips,
    distanceKm,
    drivingMinutes,
    daysDriven: new Set(days).size,
    longestStreakDays: longestRun(days),
    longestTrip,
    longestTripKm,
    months,
    busiestMonth: trips === 0 ? null : mostCommon(months.map((m) => m.distanceKm)),
    favouriteWeekday: mostCommon(weekdays),
    destinations: [...destinations]
      .map(([label, visits]) => ({ label, visits }))
      .sort((a, b) => b.visits - a.visits || a.label.localeCompare(b.label))
      .slice(0, REVIEW_DESTINATIONS),
    dayKm,
  }
}

/** One day of the calendar heatmap: how far the car went, as one of DAY_LEVELS steps. */
export interface HeatmapDay {
  date: Date
  distanceKm: number
  /** 0 for a day without driving, up to DAY_LEVELS for the year's longest days. */
  level: number
}

export const DAY_LEVELS = 4

/**
 * The year's days for a calendar heatmap, a week to a column with Monday on top: `lead` empty
 * places before 1 January fill its first week up to its weekday.
 */
export function heatmapDays(
  year: number,
  dayKm: readonly number[],
): { lead: number; days: HeatmapDay[] } {
  const most = Math.max(0, ...dayKm)
  return {
    lead: (new Date(year, 0, 1).getDay() + 6) % 7,
    days: dayKm.map((km, i) => ({
      date: new Date(year, 0, 1 + i),
      distanceKm: km,
      level: km > 0 ? Math.max(1, Math.ceil((km / most) * DAY_LEVELS)) : 0,
    })),
  }
}

const SEASONS: readonly Season[] = ['winter', 'spring', 'summer', 'autumn']

/** The season a month falls in, as the northern half of the world has them: December starts winter. */
export function seasonOf(month: number): Season {
  return SEASONS[Math.floor(((month + 1) % 12) / 3)]!
}

/** Whether the car was driven south of the equator, by where most trips ended, hidden ones left out. */
export function drivenInTheSouth(
  entries: readonly Pick<TripLogEntry, 'endLatitude' | 'isHidden'>[],
): boolean {
  const counted = entries.filter((entry) => !entry.isHidden)
  return counted.filter((entry) => entry.endLatitude < 0).length > counted.length / 2
}

/**
 * What the car used per distance in each season of the year, off the same daily counters the
 * statistics page reads. A season with too little driving to mean anything is left out.
 */
export function seasonEfficiencies(
  days: readonly DailyStat[],
  scale: CounterScale,
  unit: EnergyUnit,
  southern = false,
): SeasonEfficiency[] {
  // South of the equator the seasons are half a year apart from the north.
  const shift = southern ? 6 : 0
  return SEASONS.flatMap((season) => {
    const inSeason = days.filter(
      (day) => seasonOf((Number(day.date.slice(5, 7)) - 1 + shift) % 12) === season,
    )
    const used = efficiency(counterOverDistance(inSeason, scale), unit)
    return used ? [{ season, efficiency: used }] : []
  })
}
