import { daysApart, pad2 } from '@/utils/dates'

/** Where the calendar stands towards the turn of the year, on this device's clock. */
export type NewYear =
  /** January: the new year is here. `fresh` in its first hour. */
  | { phase: 'happy'; year: number; fresh: boolean }
  /** December, but not its last day: how many nights are left. */
  | { phase: 'days'; year: number; days: number }
  /** The last day of the year: how many seconds are left, at least one. */
  | { phase: 'countdown'; year: number; seconds: number }
  /** The rest of the year. */
  | { phase: 'none' }

const FRESH_MS = 3_600_000

export function newYearAt(now: Date): NewYear {
  const year = now.getFullYear()
  if (now.getMonth() === 0)
    return {
      phase: 'happy',
      year,
      fresh: now.getTime() - new Date(year, 0, 1).getTime() < FRESH_MS,
    }
  if (now.getMonth() !== 11) return { phase: 'none' }

  const next = new Date(year + 1, 0, 1)
  const days = daysApart(now, next)
  return days > 1
    ? { phase: 'days', year: year + 1, days }
    : {
        phase: 'countdown',
        year: year + 1,
        seconds: Math.ceil((next.getTime() - now.getTime()) / 1000),
      }
}

/** Seconds as a clock that runs down: 5025 is "1:23:45". */
export function formatCountdown(seconds: number): string {
  const hours = Math.floor(seconds / 3600)
  return `${hours}:${pad2(Math.floor(seconds / 60) % 60)}:${pad2(seconds % 60)}`
}
