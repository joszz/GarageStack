import type { TelemetrySnapshot, VehicleType } from '@/services/vehicleApi'
import { chargingKind, type ChargingKind } from './chargeSessions'
import { plugsIn } from './vehicleType'

/** Whether the dashboard shows its "charging now" card: a car that plugs in, and is charging. */
export function isChargingNow(
  status: Pick<TelemetrySnapshot, 'isCharging'> | null,
  vehicleType: VehicleType,
): boolean {
  return status?.isCharging === true && plugsIn(vehicleType)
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
