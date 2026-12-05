import type { ClimateSchedule } from '@/services/climateScheduleApi'
import type { MaintenanceItem } from '@/services/maintenanceApi'
import { DAY_MONTH, formatDate } from '@/utils/format'

type Translate = (key: string, named?: Record<string, unknown>) => string

/**
 * One line of the planner's "Coming up": the next run of a climate schedule, a maintenance item
 * coming due, or the APK running out. The same things the calendar feed puts in a calendar app,
 * read from what the page already holds, so the list follows every change made on the page.
 */
export type AgendaEntry =
  | { kind: 'climate'; key: string; at: Date; overdue: false; schedule: ClimateSchedule }
  | {
      kind: 'maintenance'
      key: string
      /** Null for an item due by distance alone: it has no date to stand on. */
      at: Date | null
      overdue: boolean
      item: MaintenanceItem
    }
  | { kind: 'apk'; key: string; at: Date; overdue: boolean }

export interface AgendaSources {
  schedules: readonly ClimateSchedule[]
  items: readonly MaintenanceItem[]
  /** The APK's last valid day, "YYYY-MM-DD", or null without a plate looked up. */
  apkExpiresOn: string | null
}

const MS_PER_DAY = 24 * 60 * 60 * 1000

/** The calendar day a date-only value ("2027-06-01", or the date part of a timestamp) names, at local midnight. */
function localDay(value: string): Date {
  const [year, month, day] = value.slice(0, 10).split('-').map(Number)
  return new Date(year!, month! - 1, day!)
}

function startOfDay(date: Date): Date {
  return new Date(date.getFullYear(), date.getMonth(), date.getDate())
}

/**
 * What is coming up, soonest first: anything overdue at the top, then everything with a date, then
 * the items coming due by distance alone. A schedule shows its next run only (its card says how it
 * repeats), and one switched off is left out, as is a maintenance item with nothing due to show.
 */
export function buildAgenda(sources: AgendaSources, now: Date = new Date()): AgendaEntry[] {
  const today = startOfDay(now)
  const entries: AgendaEntry[] = []

  for (const schedule of sources.schedules) {
    if (!schedule.enabled || !schedule.nextRunUtc) continue
    entries.push({
      kind: 'climate',
      key: `climate-${schedule.id}`,
      at: new Date(schedule.nextRunUtc),
      overdue: false,
      schedule,
    })
  }

  for (const item of sources.items) {
    const overdue = item.dueStatus === 'overdue'
    if (item.nextDueDate) {
      entries.push({
        kind: 'maintenance',
        key: `maintenance-${item.id}`,
        at: localDay(item.nextDueDate),
        overdue,
        item,
      })
    } else if (overdue || item.dueStatus === 'dueSoon') {
      entries.push({ kind: 'maintenance', key: `maintenance-${item.id}`, at: null, overdue, item })
    }
  }

  if (sources.apkExpiresOn) {
    const at = localDay(sources.apkExpiresOn)
    entries.push({ kind: 'apk', key: 'apk', at, overdue: at < today })
  }

  return entries.sort((a, b) => {
    if (a.overdue !== b.overdue) return a.overdue ? -1 : 1
    if (!a.at || !b.at) return a.at ? -1 : b.at ? 1 : 0
    return a.at.getTime() - b.at.getTime()
  })
}

/** A day as the agenda says it: "Today", "Tomorrow", "14 Dec", or with its year when not this one. */
export function dayLabel(at: Date, now: Date, t: Translate): string {
  const days = Math.round((startOfDay(at).getTime() - startOfDay(now).getTime()) / MS_PER_DAY)
  if (days === 0) return t('planner.today')
  if (days === 1) return t('planner.tomorrow')
  return at.getFullYear() === now.getFullYear()
    ? formatDate(at, DAY_MONTH)
    : formatDate(at, { ...DAY_MONTH, year: 'numeric' })
}
