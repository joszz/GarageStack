import type { ClimateSchedule, IsoWeekday } from '@/services/climateScheduleApi'
import type { AgendaEntry } from '@/utils/agenda'
import { browserTimeZone, localDateKey } from '@/utils/dates'

/** The days the week shows: today and the six after it, as the forecast covers. */
const DAYS = 7

export type WeekEvent = AgendaEntry & { at: Date }

export interface WeekDay {
  /** "YYYY-MM-DD", which the forecast's days go by too. */
  date: string
  at: Date
  events: WeekEvent[]
}

function isoWeekday(date: Date): IsoWeekday {
  return (date.getDay() || 7) as IsoWeekday
}

/**
 * The runs of a weekly schedule after its next one, up to the end of the week. None for a schedule
 * that runs once, or before the usual departure: only its next run is known. Nor for one kept in
 * another time zone than the browser's, whose times of day are not the ones on this clock.
 */
function laterRuns(schedule: ClimateSchedule, days: readonly Date[]): Date[] {
  if (
    !schedule.enabled ||
    !schedule.nextRunUtc ||
    schedule.departureLeadMinutes !== null ||
    schedule.timeZoneId !== browserTimeZone()
  )
    return []
  const next = new Date(schedule.nextRunUtc)
  const [hour, minute] = schedule.startTime.split(':').map(Number)
  return days
    .filter((day) => schedule.days.includes(isoWeekday(day)))
    .map((day) => new Date(day.getFullYear(), day.getMonth(), day.getDate(), hour, minute))
    .filter((run) => run > next)
}

/**
 * The coming week, a day at a time, with what falls on each: everything the agenda has with a date,
 * and the later runs of the weekly climate schedules, of which the agenda shows the next one only.
 */
export function buildWeek(
  entries: readonly AgendaEntry[],
  schedules: readonly ClimateSchedule[],
  now: Date = new Date(),
): WeekDay[] {
  const days = Array.from(
    { length: DAYS },
    (_, i) => new Date(now.getFullYear(), now.getMonth(), now.getDate() + i),
  )
  const events: WeekEvent[] = [
    ...entries.filter((entry): entry is WeekEvent => entry.at !== null),
    ...schedules.flatMap((schedule) =>
      laterRuns(schedule, days).map((at): WeekEvent => ({
        kind: 'climate',
        key: `climate-${schedule.id}-${localDateKey(at)}`,
        at,
        overdue: false,
        schedule,
      })),
    ),
  ].sort((a, b) => a.at.getTime() - b.at.getTime())

  return days.map((at) => {
    const date = localDateKey(at)
    return { date, at, events: events.filter((event) => localDateKey(event.at) === date) }
  })
}
