import type { ClimateSchedule } from '@/services/climateScheduleApi'
import type { MaintenanceItem } from '@/services/maintenanceApi'
import type { Reminder } from '@/services/reminderApi'
import { CLIMATE_MODE_ICONS } from '@/utils/climate'
import { MS_PER_DAY, localDay, startOfLocalDay } from '@/utils/dates'
import { expectsBeforeDueDate } from '@/utils/maintenance'
import { formatRelativeDays } from '@/utils/format'

type Translate = (key: string, named?: Record<string, unknown>) => string

/**
 * One line of the planner's "Coming up": the next run of a climate schedule, a maintenance item
 * coming due, one of the driver's reminders, or the APK running out. The same things the calendar feed puts in a calendar app,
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
      /** The date is worked out from how much the car is driven, not one the item is due on. */
      expected: boolean
      item: MaintenanceItem
    }
  | { kind: 'reminder'; key: string; at: Date; overdue: boolean; reminder: Reminder }
  | { kind: 'apk'; key: string; at: Date; overdue: boolean }

export interface AgendaSources {
  schedules: readonly ClimateSchedule[]
  items: readonly MaintenanceItem[]
  reminders: readonly Reminder[]
  /** The APK's last valid day, "YYYY-MM-DD", or null without a plate looked up. */
  apkExpiresOn: string | null
}

/**
 * What is coming up, soonest first: anything overdue at the top, then everything with a date, then
 * the items coming due by distance alone whose date cannot be told from the driving pace. A schedule shows its next run only (its card says how it
 * repeats), and one switched off is left out, as is a maintenance item with nothing due to show.
 */
export function buildAgenda(sources: AgendaSources, now: Date = new Date()): AgendaEntry[] {
  const today = startOfLocalDay(now)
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
    const expected = expectsBeforeDueDate(item)
    const day = expected ? item.expectedDueDate : item.nextDueDate
    if (!day && !overdue && item.dueStatus !== 'dueSoon') continue
    entries.push({
      kind: 'maintenance',
      key: `maintenance-${item.id}`,
      at: day ? localDay(day) : null,
      overdue,
      expected,
      item,
    })
  }

  for (const reminder of sources.reminders) {
    const at = localDay(reminder.dueOn)
    entries.push({
      kind: 'reminder',
      key: `reminder-${reminder.id}`,
      at,
      overdue: at < today,
      reminder,
    })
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

const ENTRY_ICONS = {
  maintenance: 'screwdriver-wrench',
  reminder: 'note-sticky',
  apk: 'clipboard-check',
} as const

/** The icon an entry is told apart by. */
export function entryIcon(entry: AgendaEntry): string {
  return entry.kind === 'climate'
    ? CLIMATE_MODE_ICONS[entry.schedule.mode]
    : ENTRY_ICONS[entry.kind]
}

/** What an entry is called: the name it was given, or what it is. */
export function entryTitle(entry: AgendaEntry, t: Translate): string {
  if (entry.kind === 'climate') return entry.schedule.name || t('planner.climate')
  if (entry.kind === 'reminder') return entry.reminder.name
  return entry.kind === 'maintenance' ? entry.item.name : t('planner.apk')
}

/** How far off a day is, as the agenda says it: "Today", "Tomorrow", "In 5 months", "3 weeks ago". */
export function relativeDay(at: Date, now: Date, t: Translate): string {
  const days = Math.round(
    (startOfLocalDay(at).getTime() - startOfLocalDay(now).getTime()) / MS_PER_DAY,
  )
  if (days === 0) return t('planner.today')
  if (days === 1) return t('planner.tomorrow')
  return formatRelativeDays(days)
}
