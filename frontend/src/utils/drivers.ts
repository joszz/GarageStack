import { APP_TRACKER_PREFIX, type VehicleDriver } from '@/services/driversApi'
import type { TripLogEntry } from '@/services/tripLogApi'
import { storedPhoneTrackerId } from '@/utils/phoneGps'

type Translate = (key: string, named?: Record<string, unknown>) => string

/**
 * Who drove a trip, as the trip log shows and filters it. The server decides it from the phones on
 * board; these only read what it decided.
 */

/** Two or more drivers' phones went along and nobody chose: the trip log asks who drove. */
export function asksWhoDrove(entry: TripLogEntry): boolean {
  return entry.driverId == null && (entry.onBoardDriverIds?.length ?? 0) >= 2
}

/** The drivers whose phones travelled in the trip, in the order the car's drivers are listed. */
export function driversOnBoard(
  entry: TripLogEntry,
  drivers: readonly VehicleDriver[],
): VehicleDriver[] {
  const onBoard = new Set(entry.onBoardDriverIds ?? [])
  return drivers.filter((driver) => onBoard.has(driver.id))
}

export function driverName(drivers: readonly VehicleDriver[], id: number | null | undefined) {
  return drivers.find((driver) => driver.id === id)?.name ?? null
}

/** What the trip log's driver filter narrows to: one driver, the trips nobody is known for, or all. */
export type DriverFilter = number | 'unknown' | null

export function matchesDriver(entry: TripLogEntry, filter: DriverFilter): boolean {
  if (filter === null) return true
  if (filter === 'unknown') return entry.driverId == null
  return entry.driverId === filter
}

/**
 * How a phone reads in the drivers dialog: this device, another phone with the app (by the start of
 * its random id, the only way to tell two apart), or a Dawarich tracker by its own name.
 */
export function phoneLabel(trackerId: string, t: Translate): string {
  if (!trackerId.startsWith(APP_TRACKER_PREFIX))
    return t('drivers.phone.dawarich', { id: trackerId })
  const id = trackerId.slice(APP_TRACKER_PREFIX.length)
  if (id === storedPhoneTrackerId()) return t('drivers.phone.thisDevice')
  return t('drivers.phone.app', { id: id.slice(0, 8) })
}
