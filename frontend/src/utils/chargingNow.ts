import type { TelemetrySnapshot, VehicleType } from '@/services/vehicleApi'
import { chargingKind, type ChargingKind } from './chargeSessions'
import { plugsIn } from './vehicleType'

/**
 * What the card at the top of the dashboard says about the cable: the car is `charging`, the charge
 * is `complete` (plugged in, and at the level it was set to stop at), or it is `idle` (plugged in
 * and not charging, below that level: a schedule waiting, a pause, a fault). Null when the cable is
 * out, the car does not plug in, or it does not say.
 *
 * The cable and the charge are two readings: a finished charge reports `isCharging` false while
 * `chargerConnected` stays true. No target means the car stops at 100%, as it does by default.
 */
export type ChargingNowState = 'charging' | 'complete' | 'idle'

/** The locale key of the card's title in each state. */
export const CHARGING_NOW_TITLES: Record<ChargingNowState, string> = {
  charging: 'vehicle.chargingNow.title',
  complete: 'vehicle.chargingNow.titleComplete',
  idle: 'vehicle.chargingNow.titleIdle',
}

export function chargingNowState(
  status: Pick<TelemetrySnapshot, 'isCharging' | 'chargerConnected' | 'socTargetPercent'> | null,
  socPercent: number | null,
  vehicleType: VehicleType,
): ChargingNowState | null {
  if (!status || !plugsIn(vehicleType)) return null
  if (status.isCharging === true) return 'charging'
  if (status.chargerConnected !== true) return null
  const stopsAt = clampPercent(status.socTargetPercent) ?? 100
  // Half a point of slack: the car reports 99.6 for a battery it counts as full.
  return socPercent !== null && socPercent >= stopsAt - 0.5 ? 'complete' : 'idle'
}

/**
 * Whether the charge is AC or DC. The gateway's own word for it is used when it says; some cars
 * never do (an MG reporting 0 all through a charge), and then the onboard charger tells:
 * it only works on AC, so power through it means AC. No power through it says nothing, as a DC
 * charge bypasses it and a charge only starting has none yet.
 */
export function chargeKindNow(
  chargingType: string | null,
  onboardChargerKw: number | null,
): ChargingKind | null {
  return (
    chargingKind(chargingType) ?? (onboardChargerKw !== null && onboardChargerKw > 0 ? 'AC' : null)
  )
}

/**
 * When the charge is done: the moment of the reading plus the minutes the car said were left. Null
 * without both, and once that moment has passed, as a reading that old no longer says when.
 */
export function readyAt(
  recordedAt: string | null,
  remainingMinutes: number | null,
  now: number,
): Date | null {
  if (recordedAt === null || remainingMinutes === null || remainingMinutes <= 0) return null
  const recorded = new Date(recordedAt).getTime()
  if (!Number.isFinite(recorded)) return null
  const ready = recorded + remainingMinutes * 60_000
  return ready > now ? new Date(ready) : null
}

/** A share of a whole as a percentage held between 0 and 100, null for what is not a number. */
export function clampPercent(value: number | null): number | null {
  return value === null || !Number.isFinite(value) ? null : Math.min(100, Math.max(0, value))
}
