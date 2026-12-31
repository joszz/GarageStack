import type { VehicleType } from '@/services/vehicleApi'
import { mayBurnFuel, mayPlugIn } from '@/utils/vehicleType'

export const NOTIFICATION_CATEGORY_IDS = [
  'low-tyre',
  'high-tyre',
  'slow-puncture',
  'low-ev',
  'charging-complete',
  'charging-interrupted',
  'not-plugged-in',
  'charge-for-departure',
  'engine-start',
  'unlocked-parked',
  'auto-locked',
  'doors-open-parked',
  'windows-open-parked',
  'rain-windows-open',
  'frost-warning',
  'unknown-driver',
  'moved-parked',
  'vehicle-message',
  'climate-schedule-soon',
  'climate-schedule',
  'climate-run',
  'low-12v',
  'low-fuel',
  'gateway-login',
  'data-stale',
  'place-arrival',
  'place-departure',
  'favourite-route',
  'maintenance',
  'reminder',
  'tyre-season',
  'rdw',
  'weekly-summary',
  'monthly-summary',
] as const

export type NotificationCategoryId = (typeof NOTIFICATION_CATEGORY_IDS)[number]

const LABEL_KEYS: Record<NotificationCategoryId, string> = {
  'low-tyre': 'lowTyre',
  'high-tyre': 'highTyre',
  'slow-puncture': 'slowPuncture',
  'low-ev': 'lowEv',
  'charging-complete': 'chargingComplete',
  'charging-interrupted': 'chargingInterrupted',
  'engine-start': 'engineStart',
  'unlocked-parked': 'unlockedParked',
  'auto-locked': 'autoLocked',
  'doors-open-parked': 'doorsOpenParked',
  'windows-open-parked': 'windowsOpenParked',
  'rain-windows-open': 'rainWindowsOpen',
  'frost-warning': 'frostWarning',
  'unknown-driver': 'unknownDriver',
  'not-plugged-in': 'notPluggedIn',
  'charge-for-departure': 'chargeForDeparture',
  'moved-parked': 'movedParked',
  'vehicle-message': 'vehicleMessage',
  'climate-schedule-soon': 'climateScheduleSoon',
  'climate-schedule': 'climateSchedule',
  'climate-run': 'climateRun',
  'low-12v': 'low12v',
  'low-fuel': 'lowFuel',
  'gateway-login': 'gatewayLogin',
  'data-stale': 'dataStale',
  'place-arrival': 'placeArrival',
  'place-departure': 'placeDeparture',
  'favourite-route': 'favouriteRoute',
  maintenance: 'maintenance',
  reminder: 'reminder',
  'tyre-season': 'tyreSeason',
  rdw: 'rdw',
  'weekly-summary': 'weeklySummary',
  'monthly-summary': 'monthlySummary',
}

/** The text that names a type wherever someone picks from them. */
export function notificationLabelKey(id: NotificationCategoryId): string {
  return `notifications.categories.${LABEL_KEYS[id]}`
}

// Categories the Worker only emits for a car that charges from an external charger: CheckEvSoc,
// CheckChargingStopped, CheckPlugInAsync and CheckChargeForDepartureAsync return early unless
// VehicleTypeHelper.CanCharge, so on a plain hybrid these are checklist rows that can never match
// a notification.
const PLUG_IN_ONLY_CATEGORY_IDS: readonly NotificationCategoryId[] = [
  'low-ev',
  'charging-complete',
  'charging-interrupted',
  'not-plugged-in',
  'charge-for-departure',
]

// The Worker's CheckFuelLevel only runs for a car with a combustion engine.
const FUEL_ONLY_CATEGORY_IDS: readonly NotificationCategoryId[] = ['low-fuel']

/**
 * The categories worth offering for a drivetrain. 'unknown' keeps the full list: while detection
 * is still pending, hiding a type the car does support is worse than offering one it doesn't.
 */
export function notificationCategoryIdsFor(
  vehicleType: VehicleType,
): readonly NotificationCategoryId[] {
  return NOTIFICATION_CATEGORY_IDS.filter(
    (id) =>
      (mayPlugIn(vehicleType) || !PLUG_IN_ONLY_CATEGORY_IDS.includes(id)) &&
      (mayBurnFuel(vehicleType) || !FUEL_ONLY_CATEGORY_IDS.includes(id)),
  )
}

/**
 * The types that need the weather forecast (WEATHER_ENABLED): offered only where the deployment
 * fetches it, as the RDW's only where it looks plates up.
 */
export const WEATHER_CATEGORY_IDS: readonly NotificationCategoryId[] = [
  'rain-windows-open',
  'frost-warning',
  'tyre-season',
]

// The Worker sends these without naming a car (the MG sign-in failing is about the account, and
// no car reports it), so a car's own list has nothing to switch off for them.
const ACCOUNT_WIDE_CATEGORY_IDS: readonly NotificationCategoryId[] = ['gateway-login']

/** Whether a notification of the type `id` can be about one car, and so be switched off for it. */
export function isPerCarCategory(id: NotificationCategoryId): boolean {
  return !ACCOUNT_WIDE_CATEGORY_IDS.includes(id)
}

/**
 * The types a device switches on rather than off, as NotificationCategories.OptInGroups on the
 * server: a summary every week unasked would be noise.
 */
export const OPT_IN_CATEGORY_IDS: readonly NotificationCategoryId[] = [
  'weekly-summary',
  'monthly-summary',
]

export function isOptIn(id: NotificationCategoryId): boolean {
  return OPT_IN_CATEGORY_IDS.includes(id)
}

/**
 * The types switched off for one car only, by vehicle id, on top of the device's own exclusions
 * (which leave a type out for every car). Keyed by the id as text, since that is what a JSON
 * object holds.
 */
export type VehicleExclusions = Readonly<Record<string, readonly string[]>>

/**
 * Whether the bell filtered to the car `vehicleId` lists a notification: that car's, and those
 * about no car (the account, such as the MG sign-in failing). Null is no filter: every car.
 */
export function shownForCar(
  notification: { vehicleId?: number | null },
  vehicleId: number | null,
): boolean {
  return (
    vehicleId === null || notification.vehicleId == null || notification.vehicleId === vehicleId
  )
}

/** The types switched off for the car `vehicleId`; none for a notification that names no car. */
export function vehicleExclusionsOf(
  byVehicle: VehicleExclusions,
  vehicleId: number | null | undefined,
): readonly string[] {
  return vehicleId == null ? [] : (byVehicle[String(vehicleId)] ?? [])
}

/**
 * Whether this device shows a notification of the type `id`: an opt-in type once switched on, any
 * other until switched off, and one without a known type always, since nothing can switch it off.
 * `vehicleExclusions` is what the device also switched off for the car the notification is about;
 * a type in either list stays out, as on the server (NotificationCategories.IsWanted).
 */
export function isCategoryShown(
  id: NotificationCategoryId | null,
  exclusions: readonly string[],
  inclusions: readonly string[],
  vehicleExclusions: readonly string[] = [],
): boolean {
  if (id === null) return true
  if (vehicleExclusions.includes(id)) return false
  return isOptIn(id) ? inclusions.includes(id) : !exclusions.includes(id)
}

// Maintenance notifications carry a dynamic per-item suffix (maintenance-<id>) rather than a
// single fixed string, so they're grouped under one "maintenance" id here. The driver's own reminders carry their id and
// day (reminder-due-<id>-<date>) and group as "reminder". The RDW's carry the
// recall code or the APK date (rdw-recall-<code>, rdw-apk-due-30-<date>) and group as "rdw", and
// the climate run's say what happened (climate-run-failed) and group as "climate-run". The
// notice ahead of a climate schedule names the run (climate-schedule-soon-<id>-<time>) and groups as
// "climate-schedule-soon", and "climate is on" (climate-schedule-started) as "climate-schedule". The tyre
// season reminders name the set to fit (tyre-season-winter) and group as "tyre-season".
export function notificationCategoryId(category: string | null): NotificationCategoryId | null {
  if (!category) return null
  if (category.startsWith('maintenance-')) return 'maintenance'
  if (category.startsWith('reminder-')) return 'reminder'
  if (category.startsWith('rdw-')) return 'rdw'
  if (category.startsWith('climate-run-')) return 'climate-run'
  if (category.startsWith('climate-schedule-soon-')) return 'climate-schedule-soon'
  if (category === 'climate-schedule-started') return 'climate-schedule'
  if (category.startsWith('tyre-season-')) return 'tyre-season'
  return (NOTIFICATION_CATEGORY_IDS as readonly string[]).includes(category)
    ? (category as NotificationCategoryId)
    : null
}

/** A device's own notification type choices: what it switched off, on, and off for one car only. */
export interface DeviceNotificationTypes {
  exclusions: readonly string[]
  inclusions: readonly string[]
  byVehicle: VehicleExclusions
}

/**
 * The device's choices made to fit the cars on the account, or null when they already do. Lists
 * for cars no longer there are dropped. Once only one car is left the per-car picker is gone, so
 * that car's own list is folded into the device's: what the checklist shows is then what applies,
 * the same types staying out as before. An opt-in type switched off for that car is no longer
 * switched on, since the device's own exclusions never apply to an opt-in type. Without cars (the
 * list not in yet) nothing changes.
 */
export function tidyVehicleExclusions(
  current: DeviceNotificationTypes,
  vehicleIds: readonly number[],
): DeviceNotificationTypes | null {
  if (vehicleIds.length === 0) return null
  const onAccount = new Set(vehicleIds.map(String))
  const kept = Object.entries(current.byVehicle).filter(([id]) => onAccount.has(id))

  if (vehicleIds.length > 1) {
    if (kept.length === Object.keys(current.byVehicle).length) return null
    return { ...current, byVehicle: Object.fromEntries(kept) }
  }

  if (Object.keys(current.byVehicle).length === 0) return null
  const carOff = kept[0]?.[1] ?? []
  const optIn = carOff.filter((id) => (OPT_IN_CATEGORY_IDS as readonly string[]).includes(id))
  const alerts = carOff.filter((id) => !optIn.includes(id))
  return {
    exclusions: [...new Set([...current.exclusions, ...alerts])],
    inclusions: current.inclusions.filter((id) => !optIn.includes(id)),
    byVehicle: {},
  }
}
