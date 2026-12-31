import type { TelemetrySnapshot, TripSummary } from '@/services/vehicleApi'
import type { VehicleType } from '@/stores/vehicle'
import {
  energyUnit,
  litresPer100Km,
  scaledCounter,
  todaysEnergyKwh,
  whPerKm,
  type CounterScale,
  type TodayStat,
} from '@/utils/energy'
import { burnsFuel, mayBurnFuel, mayPlugIn, plugsIn } from '@/utils/vehicleType'

/**
 * Everything the dashboard needs to know about a card, in one place: its icon, whether it is
 * visible by default for a given vehicle type, and whether the current telemetry carries
 * anything for it. What it draws is its component, named in cards/components.ts; an older card's
 * markup is in DashboardCardContent. Everything else about it lives here, so adding a card means
 * adding one entry rather than touching four lists. CONTRIBUTING has the steps.
 */
export interface CardDataContext {
  status: TelemetrySnapshot
  vehicleType: VehicleType
  latestTrip: TripSummary | null
  /** The deployment looks plates up at the RDW, and the car has one. */
  rdwPlateSet: boolean
  /** Today's statistics row, which says whether today's energy counter can be trusted. */
  todayStat: TodayStat | null
  /** How the energy counters read on this car (utils/energy). */
  counterScale: CounterScale
  /** The server answers, so a command can reach the car (useConnection). */
  reachable: boolean
}

interface CardDefinition {
  id: string
  /** FontAwesome icon, used for the skeleton, the edit-mode placeholder and plain status cards. */
  icon: string
  /** Visible on a fresh layout for this vehicle type. Defaults to visible for every type. */
  defaultVisible?: (type: VehicleType) => boolean
  /** Whether the telemetry holds a value worth showing. Defaults to "always something to show". */
  hasData?: (ctx: CardDataContext) => boolean
}

/** Whether the car reports at least one of these readings. */
function reportsAny(status: TelemetrySnapshot, readings: readonly (keyof TelemetrySnapshot)[]) {
  return readings.some((reading) => status[reading] != null)
}

export const CARD_DEFINITIONS = [
  {
    id: 'fuelLevel',
    icon: 'gas-pump',
    defaultVisible: mayBurnFuel,
    hasData: ({ status }) => status.fuelLevelPercent !== null,
  },
  {
    id: 'fuelRange',
    icon: 'road',
    defaultVisible: mayBurnFuel,
    hasData: ({ status }) => status.fuelRangeKm !== null,
  },
  {
    id: 'evBattery',
    icon: 'bolt',
    defaultVisible: mayPlugIn,
    hasData: ({ status }) => status.evSocPercent !== null,
  },
  {
    id: 'electricRange',
    icon: 'road',
    defaultVisible: mayPlugIn,
    // A hybrid picks its own moments to drive on electricity, so a range to plan with is not
    // something it has, whatever the gateway reports for it.
    hasData: ({ status, vehicleType }) => status.electricRangeKm !== null && mayPlugIn(vehicleType),
  },
  {
    id: 'charging',
    icon: 'plug',
    defaultVisible: plugsIn,
    hasData: ({ status }) => status.isCharging !== null,
  },
  { id: 'odometer', icon: 'gauge' },
  { id: 'battery12v', icon: 'battery-three-quarters' },
  // These draw nothing for a car that reports none of their readings, as the cards themselves say.
  {
    id: 'doors',
    icon: 'lock',
    hasData: ({ status }) =>
      reportsAny(status, [
        'isLocked',
        'driverDoorOpen',
        'passengerDoorOpen',
        'rearLeftDoorOpen',
        'rearRightDoorOpen',
        'bonnetOpen',
        'trunkOpen',
      ]),
  },
  {
    id: 'windows',
    icon: 'car-side',
    hasData: ({ status }) =>
      reportsAny(status, [
        'driverWindowOpen',
        'passengerWindowOpen',
        'rearLeftWindowOpen',
        'rearRightWindowOpen',
      ]),
  },
  {
    id: 'sunRoof',
    icon: 'sun',
    defaultVisible: () => false,
    hasData: ({ status }) => status.sunRoofOpen !== null,
  },
  {
    id: 'climate',
    icon: 'wind',
    hasData: ({ status }) =>
      reportsAny(status, [
        'climateOn',
        'remoteTemperature',
        'interiorTemperature',
        'exteriorTemperature',
        'heatedSeatFrontLeft',
        'heatedSeatFrontRight',
        'rearWindowDefroster',
        'steeringWheelHeating',
      ]),
  },
  {
    id: 'hvBattery',
    icon: 'battery-half',
    // Its kWh say how full the battery is only beside the capacity they are counted on.
    hasData: ({ status }) =>
      reportsAny(status, ['evSocPercent', 'hvVoltage', 'hvPower']) ||
      (status.hvSocKwh != null && (status.hvTotalCapacityKwh ?? 0) > 0),
  },
  // Only a command: without the server there is nothing to show, not even its info button.
  { id: 'findMyCar', icon: 'car-burst', hasData: ({ reachable }) => reachable },
  {
    id: 'lights',
    icon: 'lightbulb',
    hasData: ({ status }) =>
      reportsAny(status, ['lightsMainBeam', 'lightsDippedBeam', 'lightsSide']),
  },
  {
    id: 'efficiencyDistance',
    icon: 'route',
    hasData: ({ status }) => status.mileageOfTheDay !== null,
  },
  {
    id: 'efficiencyEnergy',
    icon: 'plug-circle-bolt',
    // A plug-in car's day counter only counts when it fits what left the battery and the pack it
    // is counted on is known (utils/energy).
    hasData: ({ status, todayStat, counterScale }) =>
      counterScale.unit === 'kwh'
        ? todaysEnergyKwh(status, todayStat, counterScale) !== null
        : status.powerUsageOfDay !== null,
  },
  {
    id: 'efficiencyCharge',
    icon: 'battery-full',
    defaultVisible: mayPlugIn,
    hasData: ({ status, vehicleType }) =>
      status.mileageSinceLastCharge !== null && plugsIn(vehicleType),
  },
  {
    id: 'efficiencySinceCharge',
    icon: 'charging-station',
    // Like the distance since charge: on for a car whose type is not known yet, so a layout saved
    // before this card existed gets it too, and the data check hides it on a hybrid.
    defaultVisible: mayPlugIn,
    hasData: ({ status, vehicleType, counterScale }) =>
      sinceChargeWhPerKm(status, vehicleType, counterScale) !== null,
  },
  {
    id: 'efficiencyRatio',
    icon: 'leaf',
    // Three presentations share this card: measured L/100 km on a hybrid, Wh/km on a plug-in
    // car, and a fuel economy estimate from the range computer for anything that burns fuel but
    // has no driving data yet. DashboardCardContent picks between them.
    hasData: (ctx) => hasFuelConsumption(ctx) || hasEnergyEfficiency(ctx) || hasFuelEconomy(ctx),
  },
  {
    id: 'speed',
    icon: 'gauge-high',
    defaultVisible: () => false,
    hasData: ({ status }) => status.speed !== null,
  },
  { id: 'activeTrip', icon: 'location-arrow' },
  {
    id: 'remainingCharge',
    icon: 'clock',
    defaultVisible: plugsIn,
    hasData: ({ status, vehicleType }) =>
      status.remainingChargingTime !== null && plugsIn(vehicleType),
  },
  {
    id: 'chargingSession',
    icon: 'plug-circle-bolt',
    defaultVisible: plugsIn,
    hasData: ({ vehicleType }) => plugsIn(vehicleType),
  },
  {
    id: 'batteryHeating',
    icon: 'temperature-arrow-up',
    defaultVisible: plugsIn,
    hasData: ({ vehicleType }) => plugsIn(vehicleType),
  },
  {
    id: 'topSpeed',
    icon: 'gauge-high',
    hasData: ({ latestTrip }) => latestTrip !== null && latestTrip.maxSpeedKmh !== null,
  },
  { id: 'maintenance', icon: 'screwdriver-wrench' },
  // Shown wherever there is a plate to show it for; a deployment without RDW lookups never has one.
  { id: 'rdw', icon: 'clipboard-check', hasData: ({ rdwPlateSet }) => rdwPlateSet },
  // Off until asked for: most cars have no schedule, and the climate card links to them anyway.
  { id: 'climateSchedule', icon: 'calendar-days', defaultVisible: () => false },
  // Off until asked for: a car needs a saved route first, from a trip in the trip log.
  { id: 'favouriteRoutes', icon: 'route', defaultVisible: () => false },
] as const satisfies readonly CardDefinition[]

export type CardId = (typeof CARD_DEFINITIONS)[number]['id']

export interface CardConfig {
  id: CardId
  visible: boolean
}

// The same list, widened: `as const` keeps each entry's exact shape, which hides the optional
// members from entries that leave them out. Every lookup below reads it through this view.
const DEFINITIONS: readonly (Omit<CardDefinition, 'id'> & { id: CardId })[] = CARD_DEFINITIONS

const BY_ID = new Map(DEFINITIONS.map((card) => [card.id, card]))

/** Every card id that exists, in registry order. */
export const ALL_CARD_IDS: CardId[] = DEFINITIONS.map((card) => card.id)

export function cardIcon(id: CardId): string {
  return BY_ID.get(id)!.icon
}

/**
 * Whether the vehicle reports anything for this card. Cards without data are pushed to the end
 * of a fresh layout and skipped while rendering, so an empty slot never reaches the grid.
 */
export function cardHasData(id: CardId, ctx: CardDataContext): boolean {
  return BY_ID.get(id)?.hasData?.(ctx) ?? true
}

/** The default layout for a vehicle type: visible cards first, in registry order. */
export function defaultCards(type: VehicleType = 'unknown'): CardConfig[] {
  const all = DEFINITIONS.map((card) => ({
    id: card.id,
    visible: card.defaultVisible?.(type) ?? true,
  }))
  return [...all.filter((c) => c.visible), ...all.filter((c) => !c.visible)]
}

/**
 * Wh/km since the last charge, off the battery's since-last-charge counters, for a car that
 * plugs in: the pair that held up on the ZS EV whose day counter did not (issue #551). Both
 * counters are the car's own, or both worked out by the API from the same charge: with only one of
 * them worked out, the two start from different moments and do not describe the same driving.
 */
export function sinceChargeWhPerKm(
  status: Pick<
    TelemetrySnapshot,
    | 'powerUsageSinceLastCharge'
    | 'powerUsageSinceLastChargeCalculated'
    | 'mileageSinceLastCharge'
    | 'mileageSinceLastChargeCalculated'
  >,
  vehicleType: VehicleType,
  scale: CounterScale,
): number | null {
  const samePair =
    (status.mileageSinceLastChargeCalculated === true) ===
    (status.powerUsageSinceLastChargeCalculated === true)
  return plugsIn(vehicleType) && samePair
    ? whPerKm(scaledCounter(status.powerUsageSinceLastCharge, scale), status.mileageSinceLastCharge)
    : null
}

/** Wh/km over today's driving, the efficiencyRatio card's presentation for a plug-in car. */
export function hasEnergyEfficiency({ status, todayStat, counterScale }: CardDataContext): boolean {
  return (
    counterScale.unit === 'kwh' &&
    whPerKm(todaysEnergyKwh(status, todayStat, counterScale), status.mileageOfTheDay) !== null
  )
}

/** L/100 km over today's driving, the efficiencyRatio card's presentation for a hybrid. */
export function hasFuelConsumption({ status, vehicleType }: CardDataContext): boolean {
  return (
    energyUnit(vehicleType) === 'litres' &&
    litresPer100Km(status.powerUsageOfDay, status.mileageOfTheDay) !== null
  )
}

/** Fuel economy from the range computer, the efficiencyRatio card's fallback for fuel burners. */
export function hasFuelEconomy({ status, vehicleType }: CardDataContext): boolean {
  return (
    burnsFuel(vehicleType) &&
    status.fuelRangeKm !== null &&
    status.fuelLevelPercent !== null &&
    status.fuelLevelPercent > 0
  )
}
