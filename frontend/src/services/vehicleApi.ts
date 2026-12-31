import { request, requestJson, send, buildQuery } from '@/services/apiCore'
import { decodePolyline } from '@/utils/polyline'
import { EQUIPMENT, type Equipment } from '@/utils/equipment'

/** Drivetrains the API can report, detected from the vehicle's hardware version. */
export type VehicleType = 'hev' | 'phev' | 'bev' | 'unknown'

/** The drivetrains a car can be set to: "unknown" is only ever detected. */
export type SettableVehicleType = Exclude<VehicleType, 'unknown'>

export interface Vehicle {
  id: number
  vin: string
  /** What the user calls the car, or null while it goes by its model. */
  name: string | null
  model: string | null
  series: string | null
  createdAt: string
  /** Drivetrain the API detected from the vehicle's hardware version. */
  vehicleType: VehicleType
  /** The drivetrain set in the vehicle's settings, or null while the detected one stands. */
  vehicleTypeOverride: SettableVehicleType | null
  /**
   * The traction battery's real usable capacity, from the vehicle's settings or else the
   * deployment, overriding the EV-sized figure the gateway assumes. Null leaves that figure in
   * place for a plug-in car and hides kWh entirely for a hybrid, where it is known to be wrong.
   */
  hvBatteryCapacityKwh: number | null
  /**
   * The voltage the parked car's 12 V battery is warned below, from the vehicle's settings or else
   * the deployment; 0 while that warning is off. Missing from a list an older release cached.
   */
  auxBatteryLowVolt?: number
  /** Whether the car takes a charge target, by the gateway's own test; it drops one on any other. */
  supportsTargetSoc: boolean
  /**
   * Whether the user said the car has a power tailgate, so the boot can be opened and closed
   * rather than only unlatched. Nothing the car reports tells.
   */
  hasPowerTailgate: boolean
  /**
   * The highest level the front seats' heating can be switched to remotely, by the car's
   * HeatedSeat code: 3, 1 for heating that only switches on and off, and 0 when MG offers no
   * remote seat heating on the car (the gateway drops the command).
   */
  seatHeatingMaxLevel: number
  /**
   * Whether the steering wheel heating can be switched remotely: what the user said, else the
   * car's SWH code, and on when the car sends none. The status leaves its reading out otherwise.
   */
  hasSteeringWheelHeating: boolean
  /**
   * Whether the car has a sunroof: what the user said, else the car's S35 code, and on when the car
   * sends none. The car is drawn with one, and the status says whether it is open.
   */
  hasSunroof: boolean
  /**
   * Whether the battery heating can be switched on now: false for a car whose BHI code says it
   * heats its battery only on a schedule (MG refuses the command there), true otherwise.
   */
  canHeatBatteryNow: boolean
}

/**
 * The remote climate state as the gateway reports it: off, on (normal climate), front (front
 * window defrost) or blowingonly (fan only).
 */
export type ClimateMode = 'on' | 'off' | 'front' | 'blowingonly'

export interface TelemetrySnapshot {
  id: number
  vehicleId: number
  recordedAt: string
  fuelLevelPercent: number | null
  fuelRangeKm: number | null
  odometerKm: number | null
  isLocked: boolean | null
  engineRunning: boolean | null
  climateOn: boolean | null
  /** Only the gateway's remoteClimateState names the mode, so it can be null while climateOn is set. */
  climateMode: ClimateMode | null
  driverDoorOpen: boolean | null
  passengerDoorOpen: boolean | null
  rearLeftDoorOpen: boolean | null
  rearRightDoorOpen: boolean | null
  trunkOpen: boolean | null
  bonnetOpen: boolean | null
  driverWindowOpen: boolean | null
  passengerWindowOpen: boolean | null
  rearLeftWindowOpen: boolean | null
  rearRightWindowOpen: boolean | null
  latitude: number | null
  longitude: number | null
  speed: number | null
  heading: number | null
  batteryVoltage: number | null
  interiorTemperature: number | null
  exteriorTemperature: number | null
  evSocPercent: number | null
  electricRangeKm: number | null
  isCharging: boolean | null
  sunRoofOpen: boolean | null
  tyrePressureFrontLeft: number | null
  tyrePressureFrontRight: number | null
  tyrePressureRearLeft: number | null
  tyrePressureRearRight: number | null
  mileageOfTheDay: number | null
  powerUsageOfDay: number | null
  mileageSinceLastCharge: number | null
  /** True when the car does not report that distance and the API worked it out from the odometer. */
  mileageSinceLastChargeCalculated?: boolean
  /** True when the car does not count its day's distance and the API worked it out from the odometer. */
  mileageOfTheDayCalculated?: boolean
  /** True when the car does not count its day's energy and the API worked it out from the state of charge. */
  powerUsageOfDayCalculated?: boolean
  /** The same for the energy since the last charge. */
  powerUsageSinceLastChargeCalculated?: boolean
  /** True when the car reports its rated electric range and the API worked the range out from the state of charge. */
  electricRangeEstimated?: boolean
  /** True when the parked car sent a 0 outside without measuring it; exteriorTemperature is null then. */
  exteriorTemperatureUnmeasured?: boolean
  /**
   * The voltage to hold against a warning level: the highest of the 12 V battery's last five
   * minutes or more of readings, so one dip does not count. Null while they do not reach that far.
   */
  batteryVoltageSustained?: number | null
  hvVoltage: number | null
  hvCurrent: number | null
  hvPower: number | null
  hvSocKwh: number | null
  hvTotalCapacityKwh: number | null
  powerUsageSinceLastCharge: number | null
  chargerConnected: boolean | null
  hvBatteryActive: boolean | null
  lightsMainBeam: boolean | null
  lightsDippedBeam: boolean | null
  lightsSide: boolean | null
  remoteTemperature: number | null
  heatedSeatFrontLeft: number | null
  heatedSeatFrontRight: number | null
  rearWindowDefroster: boolean | null
  steeringWheelHeating: boolean | null
  isAvailable: boolean | null
  lastVehicleStateAt: string | null
  lastChargeStateAt: string | null
  currentJourneyDistance: number | null
  chargingType: string | null
  chargingCableLock: boolean | null
  remainingChargingTime: number | null
  obcCurrent: number | null
  obcVoltage: number | null
  obcPowerSinglePhase: number | null
  obcPowerThreePhase: number | null
  batteryHeating: boolean | null
  batteryHeatingScheduleMode: string | null
  batteryHeatingScheduleStartTime: string | null
  elevation: number | null
  bmsChargeStatus: string | null
  lastChargeEndingPower: number | null
  chargingLastStartAt: string | null
  chargingLastEndAt: string | null
  // The newest reason on record, which can belong to a charge that ended long ago; the Worker
  // judges a stop by its own poll, so nothing here should present it as current.
  chargingStopReason: string | null
  socTargetPercent: number | null
  chargeCurrentLimit: string | null
  chargingScheduleMode: string | null
  chargingScheduleStartTime: string | null
  chargingScheduleEndTime: string | null
  onboardChargerPlugStatus: number | null
  offboardChargerPlugStatus: number | null
}

/**
 * One local day for the statistics page, as the API works it out from every reading of that day
 * (DailyStat). A value is null when the car reported none of it that day. `counterTotal` is in the
 * counter's own unit: kWh on a plug-in car, hundredths of a litre on a plain hybrid (utils/energy).
 */
export interface DailyStat {
  /** The local day, "YYYY-MM-DD". */
  date: string
  evSocPercent: number | null
  fuelLevelPercent: number | null
  tyrePressureFrontLeft: number | null
  tyrePressureFrontRight: number | null
  tyrePressureRearLeft: number | null
  tyrePressureRearRight: number | null
  /**
   * The 12 V battery's lowest reading of the day with the engine off, in volts: where it rests,
   * which is its health. Driving, the DC-DC converter holds it near 14 V whatever state it is in.
   */
  batteryVoltageLow: number | null
  counterTotal: number | null
  /** The same day off the since-last-charge counter, in the same unit. */
  sinceChargeTotal: number | null
  /** The day counter rose more than the since-last-charge counter allows (issue #551). */
  counterUnbacked: boolean
  /** The day's distance off the car's distance-of-the-day counter, which pairs with counterTotal. */
  distanceKm: number | null
  /** The mean of the day's outside temperature readings, in degrees Celsius. */
  exteriorTemperature?: number | null
  /** The coldest and the warmest of those readings. */
  exteriorTemperatureLow?: number | null
  exteriorTemperatureHigh?: number | null
  /** The warmest the cabin got that day, in degrees Celsius. */
  interiorTemperatureHigh?: number | null
  /** A car that does not count its days drove, and what it used is not known. Never set for one that counts. */
  energyUnknown?: boolean
}

/** Half an hour of the temperature in and outside the car: the mean of its readings, in degrees Celsius. */
export interface TemperaturePoint {
  /** When the half hour starts. */
  at: string
  /** Null when the car reported none, as while it sleeps. */
  interiorTemperature: number | null
  exteriorTemperature: number | null
}

export interface VehicleAggregateStats {
  climateUsagePct: number | null
  climateOnSnapshots: number
  totalClimateSnapshots: number
}

export interface ChargeSession {
  startedAt: string
  endedAt: string | null
  startSocPercent: number | null
  endSocPercent: number | null
  chargingType: string | null
  odometerKm: number | null
  latitude: number | null
  longitude: number | null
  startBatteryKwh: number | null
  endBatteryKwh: number | null
  /**
   * Change in the reported battery energy reading, not energy drawn from the charger. On anything
   * but a BEV the gateway scales it by MG's nominal pack: see `utils/chargeSessions.ts`.
   */
  batteryEnergyGainedKwh: number | null
  maxPowerKw: number | null
  /**
   * No reading caught it charging: rebuilt from the times the car reported afterwards, with the
   * levels from just before and after it, and no power.
   */
  isUnseen?: boolean
}

export interface ChargeSessionPowerPoint {
  recordedAt: string
  powerKw: number
}

/**
 * Why a trip point is there, when the car did not report it while driving: `anchored` is a parked
 * position added where the trip left or reached it, `manual` was placed by someone editing the trip.
 */
export type TripPointSource = 'anchored' | 'manual' | 'phone'

export interface TripPoint {
  recordedAt: string
  latitude: number
  longitude: number
  speed: number | null
  /** Absent for a fix the car reported while driving. */
  source?: TripPointSource
}

/** A trip without its fixes, with the figures the API reads off them. */
export interface TripSummary {
  index: number
  /** The saved trip's id, or null for one the Worker has not saved yet, such as the one being driven. */
  id: number | null
  startedAt: string
  endedAt: string
  distanceKm: number
  pointCount: number
  /** Where the trip ended. */
  endLatitude: number | null
  endLongitude: number | null
  /** The highest speed any fix reported, null when none carried a speed. */
  maxSpeedKmh: number | null
  /** The mean of the speeds reported while moving, null when none was. */
  avgMovingSpeedKmh: number | null
  /** How many fixes that average is taken over, to weigh it against other trips'. */
  movingSpeedSamples: number
}

export interface Trip extends TripSummary {
  points: TripPoint[]
}

/**
 * A trip as `format=compact` serves it: its fixes as an encoded polyline, the milliseconds from
 * each fix to the next (from the trip's start for the first) and the speeds, about half the size
 * of a JSON object per fix.
 */
export interface CompactTrip extends TripSummary {
  line: string
  intervalsMs: number[]
  speeds: (number | null)[]
  /** Each fix's source, left out when every fix is one the car reported while driving. */
  sources?: (TripPointSource | null)[]
}

/** The compact trip as the plain one it was packed from. */
export function unpackTrip({ line, intervalsMs, speeds, sources, ...summary }: CompactTrip): Trip {
  let at = Date.parse(summary.startedAt)
  const points = decodePolyline(line).map(([latitude, longitude], i): TripPoint => {
    at += intervalsMs[i] ?? 0
    const point = {
      recordedAt: new Date(at).toISOString(),
      latitude,
      longitude,
      speed: speeds[i] ?? null,
    }
    const source = sources?.[i]
    return source ? { ...point, source } : point
  })
  return { ...summary, points }
}

/**
 * The gateway's answer to a command, pushed over SignalR once the car carried it out or refused.
 * `command` is the name it was sent under (e.g. "lock"); `detail` is the gateway's reason for a
 * refusal, in its own words (English), or null.
 */
export interface CommandResult {
  command: string
  success: boolean
  detail: string | null
}

/**
 * Every per-car setting, in the API's units (kWh, bar, volts, percent). Null is a value not set,
 * which takes the deployment's default.
 */
export interface VehicleSettingsValues {
  hvBatteryCapacityKwh: number | null
  tyreLowBar: number | null
  tyreGoodBar: number | null
  tyreHighBar: number | null
  tyreDropBar: number | null
  auxBatteryLowVolt: number | null
  lowFuelPercent: number | null
  lowEvPercent: number | null
  /** How long climate runs when started, in minutes: 10 to 40 in steps of 10. */
  climateRunMinutes: number | null
  vehicleType: SettableVehicleType | null
  /** What the user calls the car, up to VEHICLE_NAME_MAX_LENGTH characters. */
  name: string | null
}

/** The longest name the API takes for a car (VehicleSettingsRules.MaxNameLength). */
export const VEHICLE_NAME_MAX_LENGTH = 30

/**
 * A car's own settings, and the deployment default each empty one takes (the detected type for
 * vehicleType, MG's own name for name).
 */
export interface VehicleSettings {
  values: VehicleSettingsValues
  defaults: VehicleSettingsValues
}

export interface TyrePressureThresholds {
  lowBar: number
  goodBar: number
  highBar: number
  /** How far one tyre may fall behind the other three over the trend's days: a slow puncture. */
  dropBar: number
}

/** Each tyre's change against the other three, in bar: negative when it lost air the others kept. */
export interface TyreChanges {
  frontLeft: number
  frontRight: number
  rearLeft: number
  rearRight: number
  /** How many days with all four readings the changes rest on. */
  days: number
}

export interface TyreHistory {
  /** A month of days, the same rows as dailyStats. */
  days: DailyStat[]
  /** Null until there are a week's readings of all four tyres. */
  trend: TyreChanges | null
  /** The days the trend is measured over. */
  trendDays: number
  /**
   * The tyres losing air, by the slow-puncture alert's own rule: behind the others by the drop
   * threshold, and down themselves too. Decided by the API so the dialog and the alert agree.
   */
  losing: Exclude<keyof TyreChanges, 'days'>[]
}

export const vehicleApi = {
  list: () => request<Vehicle[]>('/api/vehicles'),
  status: (vin: string) => request<TelemetrySnapshot>(`/api/vehicles/${vin}/status`),
  chargeSessions: (vin: string, from?: string, to?: string) =>
    request<ChargeSession[]>(`/api/vehicles/${vin}/charge-sessions${buildQuery({ from, to })}`),
  /** One session's power curve, from its start to its end, or to now while it charges. */
  chargePower: (vin: string, from: string, to?: string) =>
    request<ChargeSessionPowerPoint[]>(
      `/api/vehicles/${vin}/charge-sessions/power${buildQuery({ from, to })}`,
    ),
  /** The car's own thresholds, or the deployment's without a vin. */
  tyrePressureThresholds: (vin?: string) =>
    request<TyrePressureThresholds>(
      vin
        ? `/api/vehicles/${vin}/tyre-pressure-thresholds`
        : '/api/vehicles/tyre-pressure-thresholds',
    ),
  settings: (vin: string) => request<VehicleSettings>(`/api/vehicles/${vin}/settings`),
  /** Changes only the fields given; null puts one back to the deployment default. */
  updateSettings: (vin: string, changes: Partial<VehicleSettingsValues>) =>
    requestJson<VehicleSettings>(`/api/vehicles/${vin}/settings`, 'PATCH', changes),
  config: (vin: string) => request<Record<string, string>>(`/api/vehicles/${vin}/config`),
  /** Says whether the car has the equipment; answers with what was saved. */
  setEquipment: (vin: string, equipment: Equipment, enabled: boolean) =>
    requestJson<{ enabled: boolean }>(`/api/vehicles/${vin}/${EQUIPMENT[equipment].route}`, 'PUT', {
      enabled,
    }),
  /** One row per local day from `from` to `to` ("YYYY-MM-DD"), in the browser's time zone. */
  dailyStats: (vin: string, from: string, to: string, timeZone: string) =>
    request<DailyStat[]>(`/api/vehicles/${vin}/stats/daily${buildQuery({ from, to, timeZone })}`),
  /** A month of daily tyre pressures, in the browser's days, and each tyre's trend against the others. */
  tyreHistory: (vin: string, timeZone: string) =>
    request<TyreHistory>(`/api/vehicles/${vin}/tyres${buildQuery({ timeZone })}`),
  /** The temperature in and outside the car over the last 48 hours, one point per half hour. */
  temperatures: (vin: string) => request<TemperaturePoint[]>(`/api/vehicles/${vin}/temperatures`),
  // Compact: up to 90 days of fixes, which as an object each would be twice the download.
  trips: async (vin: string, from?: string, to?: string) => {
    const query = buildQuery({ from, to, format: 'compact' })
    const trips = await request<CompactTrip[]>(`/api/vehicles/${vin}/trips${query}`)
    return trips.map(unpackTrip)
  },
  /** The same period of trips without their fixes, for pages that only need the figures. */
  tripSummaries: (vin: string, from?: string, to?: string) => {
    const query = buildQuery({ from, to, points: false })
    return request<TripSummary[]>(`/api/vehicles/${vin}/trips${query}`)
  },
  /** The newest trip, or undefined when the vehicle has none (the API answers 204). */
  latestTrip: (vin: string) => request<Trip | undefined>(`/api/vehicles/${vin}/trips/latest`),
  sendCommand: (vin: string, command: string, value: string) =>
    send(`/api/vehicles/${vin}/commands/${command}`, 'POST', { value }),
  stats: (vin: string, from?: string, to?: string) => {
    const query = buildQuery({ from, to })
    return request<VehicleAggregateStats>(`/api/vehicles/${vin}/stats${query}`)
  },
}
