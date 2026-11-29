import type { ClimateMode, TelemetrySnapshot } from '@/services/vehicleApi'
import type { ChipOption } from './chips'

/** The modes climate can run in; off is the climate switch rather than a mode. */
export type ClimateOnMode = Exclude<ClimateMode, 'off'>

export const CLIMATE_ON_MODES: readonly ClimateOnMode[] = ['on', 'blowingonly', 'front']

/** The icon each mode shows with, on its chip and on a schedule's card. */
export const CLIMATE_MODE_ICONS: Readonly<Record<ClimateOnMode, string>> = {
  on: 'wind',
  blowingonly: 'fan',
  front: 'snowflake',
}

/**
 * What climate is doing, from both fields that describe it: switched off wins, and climate that is
 * on without a mode (the older climate/on topic names none) counts as normal climate. Null when
 * neither field is known.
 */
export function climateModeOf(
  status: Pick<TelemetrySnapshot, 'climateOn' | 'climateMode'>,
): ClimateMode | null {
  if (status.climateOn === false) return 'off'
  if (status.climateOn === true)
    return status.climateMode && status.climateMode !== 'off' ? status.climateMode : 'on'
  return status.climateMode ?? null
}

/**
 * How long climate can be kept on, in minutes: whole numbers of the car's own 10-minute cycle, as
 * ClimateRunLimits on the server.
 */
export const CLIMATE_RUN_MINUTES = [10, 20, 30, 40] as const
export type ClimateRunMinutes = (typeof CLIMATE_RUN_MINUTES)[number]
export const CLIMATE_RUN_STEP_MINUTES = 10
export const CLIMATE_RUN_MAX_MINUTES = 40
export const CLIMATE_RUN_DEFAULT_MINUTES: ClimateRunMinutes = 10

/** `minutes` as one of the lengths a run takes, or the car's own 10 for anything else. */
export function climateRunMinutesOf(minutes: number | null | undefined): ClimateRunMinutes {
  return CLIMATE_RUN_MINUTES.find((m) => m === minutes) ?? CLIMATE_RUN_DEFAULT_MINUTES
}

/** The run lengths as chips, labelled with `label` (such as "20 min"). */
export function climateRunOptions(
  label: (minutes: number) => string,
): ChipOption<ClimateRunMinutes>[] {
  return CLIMATE_RUN_MINUTES.map((minutes) => ({ value: minutes, label: label(minutes) }))
}

/** The climate modes as chips, labelled from control.mode.*. */
export function climateModeOptions(t: (key: string) => string): ChipOption<ClimateOnMode>[] {
  return CLIMATE_ON_MODES.map((mode) => ({
    value: mode,
    label: t(`control.mode.${mode}`),
    icon: CLIMATE_MODE_ICONS[mode],
  }))
}

/** The car takes whole degrees Celsius in this range for its target temperature. */
export const CLIMATE_TEMPERATURE_MIN_C = 16
export const CLIMATE_TEMPERATURE_MAX_C = 28
/** Seat heating runs from 0 (off) to 3 (high). */
export const SEAT_LEVEL_MAX = 3
