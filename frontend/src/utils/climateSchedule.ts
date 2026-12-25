import type {
  ClimateSchedule,
  ClimateScheduleOutcome,
  IsoWeekday,
} from '@/services/climateScheduleApi'
import { MS_PER_DAY, startOfLocalDay } from '@/utils/dates'
import type { UsualDeparture } from '@/services/commutePlacesApi'
import { DAY_MONTH, formatDate, formatNumber, formatTime, formatTimeOfDay } from '@/utils/format'
import { CLIMATE_RUN_DEFAULT_MINUTES } from '@/utils/climate'
import type { UnitFormatter } from '@/utils/units'

type Translate = (key: string, named?: Record<string, unknown>) => string

export const WEEKDAYS: readonly IsoWeekday[] = [1, 2, 3, 4, 5, 6, 7]
export const WORKWEEK: readonly IsoWeekday[] = [1, 2, 3, 4, 5]
export const WEEKEND: readonly IsoWeekday[] = [6, 7]

/** How long before the usual departure a schedule may start, in minutes, as the API checks it. */
export const DEPARTURE_LEAD = { min: 5, max: 60, step: 5, default: 15 } as const

/** The name of an ISO weekday in the interface language. 1 January 2024 was a Monday. */
export function weekdayName(day: IsoWeekday, style: 'narrow' | 'short' | 'long' = 'short'): string {
  return formatDate(new Date(Date.UTC(2024, 0, day)), { weekday: style, timeZone: 'UTC' })
}

function sameDays(days: readonly IsoWeekday[], set: readonly IsoWeekday[]): boolean {
  return days.length === set.length && set.every((d) => days.includes(d))
}

/** "Every day", "Weekdays", "Weekend", "Once" or the days themselves ("Mon, Wed, Fri"). */
export function daysSummary(days: readonly IsoWeekday[], t: Translate): string {
  if (days.length === 0) return t('climateSchedules.days.once')
  if (sameDays(days, WEEKDAYS)) return t('climateSchedules.days.everyDay')
  if (sameDays(days, WORKWEEK)) return t('climateSchedules.days.weekdays')
  if (sameDays(days, WEEKEND)) return t('climateSchedules.days.weekend')
  return [...days]
    .sort((a, b) => a - b)
    .map((d) => weekdayName(d))
    .join(', ')
}

function localDay(date: Date): number {
  return Math.round(startOfLocalDay(date).getTime() / MS_PER_DAY)
}

/** When a run is or was, from where the browser stands: "Today 07:30", "Tomorrow 07:30", "Monday 07:30" or a date. */
export function runLabel(iso: string, now: Date, t: Translate): string {
  const at = new Date(iso)
  const time = formatTime(at)
  const days = localDay(at) - localDay(now)
  if (days === 0) return t('climateSchedules.when.today', { time })
  if (days === 1) return t('climateSchedules.when.tomorrow', { time })
  if (days === -1) return t('climateSchedules.when.yesterday', { time })
  if (days > 1 && days < 7) return `${formatDate(at, { weekday: 'long' })} ${time}`
  return `${formatDate(at, DAY_MONTH)} ${time}`
}

/** The run the user skipped, while it is still ahead and can be undone; null otherwise. */
export function skippedRun(
  schedule: Pick<ClimateSchedule, 'skippedRunUtc'>,
  now: Date,
): string | null {
  const skipped = schedule.skippedRunUtc
  return skipped !== null && new Date(skipped) > now ? skipped : null
}

/**
 * A run split for a narrow dashboard card: the time, and the day when it is not today (the
 * weekday within the week, else the date).
 */
export function runParts(iso: string, now: Date): { time: string; day: string | null } {
  const at = new Date(iso)
  const days = localDay(at) - localDay(now)
  const day =
    days === 0
      ? null
      : days > 0 && days < 7
        ? formatDate(at, { weekday: 'short' })
        : formatDate(at, DAY_MONTH)
  // No leading zero: every character counts on the card.
  return { time: formatTime(at, { hour: 'numeric', minute: '2-digit' }), day }
}

/**
 * What a run sets, in brief: "21 °C · 30 min · Rear defroster · Seat heating", or the mode for fan
 * only and front defrost. The length shows only past the car's own 10 minutes.
 */
export function settingsSummary(
  schedule: Pick<
    ClimateSchedule,
    | 'mode'
    | 'temperatureC'
    | 'rearDefroster'
    | 'seatLeftLevel'
    | 'seatRightLevel'
    | 'durationMinutes'
  >,
  t: Translate,
  units: UnitFormatter,
): string {
  const parts = [
    schedule.mode === 'on'
      ? units.format('temperature', schedule.temperatureC, { decimals: 0 })!
      : t(`control.mode.${schedule.mode}`),
  ]
  if (schedule.durationMinutes > CLIMATE_RUN_DEFAULT_MINUTES)
    parts.push(
      t('control.climateRun.minutes', { minutes: formatNumber(schedule.durationMinutes, 0) }),
    )
  if (schedule.rearDefroster) parts.push(t('control.rearDefroster'))
  if (schedule.seatLeftLevel > 0 || schedule.seatRightLevel > 0)
    parts.push(t('climateSchedules.seatHeating'))
  return parts.join(' · ')
}

/**
 * When a schedule before the usual departure starts: "15 min before leaving Home", or without the
 * place while it is not known (yet).
 */
export function departureLabel(leadMinutes: number, place: string | null, t: Translate): string {
  const minutes = formatNumber(leadMinutes, 0)
  return place === null
    ? t('climateSchedules.beforeLeavingSomewhere', { minutes })
    : t('climateSchedules.beforeLeaving', { minutes, place })
}

/**
 * The usual departures in brief, weekdays that share a time together: "Weekdays 07:40" or
 * "Mon, Wed 07:40 · Fri 08:10". Empty when there is no routine.
 */
export function usualDeparturesSummary(
  departures: readonly UsualDeparture[],
  t: Translate,
): string {
  const byTime = new Map<string, IsoWeekday[]>()
  for (const { day, time } of departures) byTime.set(time, [...(byTime.get(time) ?? []), day])
  return [...byTime]
    .map(([time, days]) => `${daysSummary(days, t)} ${formatTimeOfDay(time)}`)
    .join(' · ')
}

const OUTCOME_VARIANTS: Record<ClimateScheduleOutcome, 'success' | 'warning' | 'danger' | 'info'> =
  {
    running: 'info',
    started: 'success',
    failed: 'danger',
    unconfirmed: 'warning',
    skippedDriving: 'info',
    skippedTemperature: 'info',
    skippedAway: 'info',
    missed: 'warning',
  }

/** The badge colour for how a run went. */
export function outcomeVariant(outcome: ClimateScheduleOutcome) {
  return OUTCOME_VARIANTS[outcome]
}

/** A run that did not do what it should: worth a second look in the list. */
export function needsAttention(schedule: Pick<ClimateSchedule, 'lastRunOutcome'>): boolean {
  const outcome = schedule.lastRunOutcome
  return (
    outcome !== null &&
    OUTCOME_VARIANTS[outcome] !== 'success' &&
    OUTCOME_VARIANTS[outcome] !== 'info'
  )
}

const COMMAND_LABEL_KEYS: Record<string, string> = {
  'climate-temperature': 'control.temperature',
  climate: 'control.climate',
  'rear-defroster': 'control.rearDefroster',
  'seat-left': 'vehicle.climateDetail.seatLeft',
  'seat-right': 'vehicle.climateDetail.seatRight',
}

/** The control a run's command belongs to, as the climate popup names it. */
export function commandLabel(command: string, t: Translate): string {
  const key = COMMAND_LABEL_KEYS[command]
  return key ? t(key) : command
}
