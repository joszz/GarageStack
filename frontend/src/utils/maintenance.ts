import type {
  MaintenanceCost,
  MaintenanceDueStatus,
  MaintenanceItem,
} from '@/services/maintenanceApi'
import { localDay, MS_PER_DAY } from '@/utils/dates'
import { DAY_MONTH, formatDate, numberLocale } from '@/utils/format'
import { ODOMETER_FORMAT, type UnitFormatter } from '@/utils/units'

type Translate = (key: string, named?: Record<string, unknown>) => string

/**
 * The colour a due status is shown in, on the maintenance page, its detail dialog and the
 * dashboard card alike. An item with no service on record yet is information, not a warning.
 */
export function dueStatusVariant(
  status: MaintenanceDueStatus,
): 'success' | 'warning' | 'danger' | 'info' {
  if (status === 'overdue') return 'danger'
  if (status === 'dueSoon') return 'warning'
  if (status === 'ok') return 'success'
  return 'info'
}

// The second of two phrases that each can start a line: "Every 12 months" reads on in lower case.
function readOn(text: string): string {
  return text.charAt(0).toLocaleLowerCase(numberLocale()) + text.slice(1)
}

/** "Every 15,000 km or every 12 months", built from whichever intervals the item defines. */
export function formatIntervalSummary(
  item: Pick<MaintenanceItem, 'intervalKm' | 'intervalMonths'>,
  t: Translate,
  units: UnitFormatter,
): string {
  const parts: string[] = []
  if (item.intervalKm != null)
    parts.push(
      t('maintenance.everyDistance', {
        distance: units.format('distance', item.intervalKm, ODOMETER_FORMAT),
      }),
    )
  if (item.intervalMonths != null) {
    const months = t('maintenance.everyMonths', { months: item.intervalMonths })
    parts.push(parts.length > 0 ? readOn(months) : months)
  }
  return parts.join(` ${t('maintenance.or')} `)
}

/**
 * Whether the item is expected to come due by its distance, before any date it is due on. Not once
 * it is overdue: then the date it was due on is what counts.
 */
export function expectsBeforeDueDate(
  item: Pick<MaintenanceItem, 'dueStatus' | 'nextDueDate' | 'expectedDueDate'>,
): boolean {
  if (!item.expectedDueDate || item.dueStatus === 'overdue') return false
  return !item.nextDueDate || localDay(item.expectedDueDate) < localDay(item.nextDueDate)
}

/** "23 May 2027 or 25,500 km": when the item is due, from whichever intervals it counts. */
export function formatNextDue(
  item: Pick<MaintenanceItem, 'nextDueDate' | 'nextDueOdometerKm'>,
  t: Translate,
  units: UnitFormatter,
): string {
  const parts: string[] = []
  if (item.nextDueDate)
    parts.push(formatDate(localDay(item.nextDueDate), { ...DAY_MONTH, year: 'numeric' }))
  const distance = units.format('distance', item.nextDueOdometerKm, ODOMETER_FORMAT)
  if (distance) parts.push(distance)
  return parts.join(` ${t('maintenance.or')} `)
}

const DAYS_PER_MONTH = 30.44

// The days between the last service and the due date, as the API counts them
// (MaintenanceDueCalculator), so the bar and the status agree.
function intervalDays(
  months: number,
  {
    lastServiceDate,
    nextDueDate,
  }: Partial<Pick<MaintenanceItem, 'lastServiceDate' | 'nextDueDate'>>,
): number {
  if (!lastServiceDate || !nextDueDate) return months * DAYS_PER_MONTH
  return Math.round(
    (localDay(nextDueDate).getTime() - localDay(lastServiceDate).getTime()) / MS_PER_DAY,
  )
}

/**
 * How much of its interval has passed, from 0 to 1, by whichever of distance and time is further
 * along: that one decides when it is due. Null while neither counts yet.
 */
export function intervalUsed(
  item: Pick<MaintenanceItem, 'intervalKm' | 'intervalMonths' | 'kmRemaining' | 'daysRemaining'> &
    Partial<Pick<MaintenanceItem, 'lastServiceDate' | 'nextDueDate'>>,
): number | null {
  const used: number[] = []
  if (item.intervalKm && item.kmRemaining !== null)
    used.push(1 - item.kmRemaining / item.intervalKm)
  if (item.intervalMonths && item.daysRemaining !== null)
    used.push(1 - item.daysRemaining / intervalDays(item.intervalMonths, item))
  return used.length === 0 ? null : Math.min(1, Math.max(0, ...used))
}

/** What the services cost: in the calendar year so far, the year before, and over all of them. */
export interface CostTotals {
  thisYear: number
  lastYear: number
  allTime: number
}

/**
 * The costs added up by the calendar year each service was done in. Null without any cost, so
 * a car whose history holds none shows no totals at all rather than three zeroes.
 */
export function costTotals(
  costs: readonly Pick<MaintenanceCost, 'performedAt' | 'cost'>[],
  today: Date = new Date(),
): CostTotals | null {
  if (costs.length === 0) return null
  const year = today.getFullYear()
  const totals: CostTotals = { thisYear: 0, lastYear: 0, allTime: 0 }
  for (const { performedAt, cost } of costs) {
    // A service is on a day, sent as its midnight in UTC: west of there that is still the day before.
    const performed = localDay(performedAt).getFullYear()
    if (performed === year) totals.thisYear += cost
    else if (performed === year - 1) totals.lastYear += cost
    totals.allTime += cost
  }
  return totals
}
