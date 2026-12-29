import { describe, it, expect } from 'vitest'
import {
  ALL_CARD_IDS,
  cardHasData,
  cardIcon,
  defaultCards,
  hasEnergyEfficiency,
  hasFuelConsumption,
  type CardDataContext,
  type CardId,
} from '@/cards/registry'
import type { TelemetrySnapshot, TripSummary } from '@/services/vehicleApi'
import { tripSummary } from '@/services/__tests__/tripFixtures'
import type { VehicleType } from '@/stores/vehicle'
import { counterScale, energyUnit, type CounterScale } from '@/utils/energy'

function context(
  status: Partial<TelemetrySnapshot>,
  vehicleType: VehicleType = 'phev',
  latestTrip: TripSummary | null = null,
  rdwPlateSet = false,
  // Counters already on the car's real pack, unless a test says otherwise.
  scale: CounterScale = { unit: energyUnit(vehicleType), factor: 1 },
): CardDataContext {
  return {
    status: status as TelemetrySnapshot,
    vehicleType,
    latestTrip,
    rdwPlateSet,
    todayStat: null,
    counterScale: scale,
    reachable: true,
  }
}

describe('card registry', () => {
  it('gives every card an icon', () => {
    const withoutIcon = ALL_CARD_IDS.filter((id) => !cardIcon(id))

    expect(withoutIcon).toEqual([])
  })

  it('shows the RDW card only for a plate the deployment looks up', () => {
    expect(cardHasData('rdw', context({}))).toBe(false)
    expect(cardHasData('rdw', context({}, 'phev', null, true))).toBe(true)
  })

  it('leaves the find-my-car command out while the server cannot be reached', () => {
    expect(cardHasData('findMyCar', context({}))).toBe(true)
    expect(cardHasData('findMyCar', { ...context({}), reachable: false })).toBe(false)
  })

  it('treats a card without a predicate as always having data', () => {
    expect(cardHasData('odometer', context({}))).toBe(true)
  })

  it('reports no data for a value the vehicle does not send', () => {
    expect(cardHasData('fuelLevel', context({ fuelLevelPercent: null }))).toBe(false)
    expect(cardHasData('fuelLevel', context({ fuelLevelPercent: 42 }))).toBe(true)
  })

  // An MG4 can leave the windows out altogether: its card drew nothing in a slot of its own.
  it.each([
    ['doors', { isLocked: null, trunkOpen: null }, { isLocked: true }],
    ['windows', { driverWindowOpen: null }, { rearLeftWindowOpen: false }],
    ['lights', { lightsSide: null }, { lightsSide: false }],
    ['climate', { climateOn: null }, { exteriorTemperature: 0 }],
    ['hvBattery', { evSocPercent: null, hvPower: null }, { hvPower: 0 }],
    ['hvBattery', { hvSocKwh: 30 }, { hvSocKwh: 30, hvTotalCapacityKwh: 54 }],
  ] as const)('leaves the %s card out for a car that reports none of it', (id, none, some) => {
    expect(cardHasData(id, context(none))).toBe(false)
    expect(cardHasData(id, context(some))).toBe(true)
  })

  it('hides charge-related cards on a vehicle that cannot charge externally', () => {
    const charging = { remainingChargingTime: 30, mileageSinceLastCharge: 12 }
    expect(cardHasData('remainingCharge', context(charging, 'hev'))).toBe(false)
    expect(cardHasData('remainingCharge', context(charging, 'bev'))).toBe(true)
    expect(cardHasData('chargingSession', context({}, 'hev'))).toBe(false)
    expect(cardHasData('batteryHeating', context({}, 'bev'))).toBe(true)
  })

  it('shows an electric range on a plug-in car but never on a hybrid', () => {
    const range = { electricRangeKm: 212 }
    expect(cardHasData('electricRange', context(range, 'bev'))).toBe(true)
    expect(cardHasData('electricRange', context(range, 'phev'))).toBe(true)
    expect(cardHasData('electricRange', context(range, 'unknown'))).toBe(true)
    expect(cardHasData('electricRange', context(range, 'hev'))).toBe(false)
    expect(cardHasData('electricRange', context({ electricRangeKm: null }, 'bev'))).toBe(false)
  })

  it('waits for the vehicle type before claiming since-charge efficiency', () => {
    const status = { mileageSinceLastCharge: 25 }
    expect(cardHasData('efficiencyCharge', context(status, 'unknown'))).toBe(false)
    expect(cardHasData('efficiencyCharge', context(status, 'hev'))).toBe(false)
    expect(cardHasData('efficiencyCharge', context(status, 'bev'))).toBe(true)
  })

  // The car's own energy counter over a distance GarageStack worked out would mix two windows.
  it('has no efficiency since the last charge where the distance was worked out, but still the distance', () => {
    const status = {
      powerUsageSinceLastCharge: 8.2,
      mileageSinceLastCharge: 46,
      mileageSinceLastChargeCalculated: true,
    }

    expect(cardHasData('efficiencySinceCharge', context(status, 'bev'))).toBe(false)
    expect(cardHasData('efficiencyCharge', context(status, 'bev'))).toBe(true)
  })

  it('has it where both were worked out, from the same charge', () => {
    const status = {
      powerUsageSinceLastCharge: 8.2,
      powerUsageSinceLastChargeCalculated: true,
      mileageSinceLastCharge: 46,
      mileageSinceLastChargeCalculated: true,
    }

    expect(cardHasData('efficiencySinceCharge', context(status, 'bev'))).toBe(true)
  })

  it('shows efficiency since the last charge for a car that plugs in and has driven', () => {
    const status = { powerUsageSinceLastCharge: 11.12, mileageSinceLastCharge: 46 }
    expect(cardHasData('efficiencySinceCharge', context(status, 'bev'))).toBe(true)
    expect(cardHasData('efficiencySinceCharge', context(status, 'phev'))).toBe(true)
    expect(cardHasData('efficiencySinceCharge', context(status, 'unknown'))).toBe(false)
    expect(cardHasData('efficiencySinceCharge', context(status, 'hev'))).toBe(false)
    const parked = { powerUsageSinceLastCharge: 0.4, mileageSinceLastCharge: 0 }
    expect(cardHasData('efficiencySinceCharge', context(parked, 'bev'))).toBe(false)
  })

  it('accepts any presentation of the efficiency ratio card', () => {
    const energy = context({ powerUsageOfDay: 8, mileageOfTheDay: 40 }, 'bev')
    const consumption = context({ powerUsageOfDay: 394, mileageOfTheDay: 59 }, 'hev')
    const fuel = context({ fuelRangeKm: 400, fuelLevelPercent: 50 }, 'hev')
    const neither = context({ powerUsageOfDay: null, mileageOfTheDay: null }, 'bev')

    expect(cardHasData('efficiencyRatio', energy)).toBe(true)
    expect(cardHasData('efficiencyRatio', consumption)).toBe(true)
    expect(cardHasData('efficiencyRatio', fuel)).toBe(true)
    expect(cardHasData('efficiencyRatio', neither)).toBe(false)
  })

  it('splits the efficiency ratio by what the energy counter measures', () => {
    const driven = { powerUsageOfDay: 394, mileageOfTheDay: 59 }

    // A hybrid's counter is fuel, so Wh/km would be nonsense and L/100 km is the reading
    expect(hasEnergyEfficiency(context(driven, 'hev'))).toBe(false)
    expect(hasFuelConsumption(context(driven, 'hev'))).toBe(true)

    // A plug-in car cycles a real pack, so the counter is kWh and stays Wh/km
    expect(hasEnergyEfficiency(context(driven, 'phev'))).toBe(true)
    expect(hasFuelConsumption(context(driven, 'phev'))).toBe(false)
  })

  // Issue #551: 141 kWh on a 3 km day, with 11 kWh used since the last charge.
  it('hides a plug-in day counter that does not fit what left the battery', () => {
    const status = {
      powerUsageOfDay: 141.12,
      powerUsageSinceLastCharge: 11.12,
      mileageOfTheDay: 3,
      isCharging: false,
      chargingLastEndAt: null,
    }
    expect(cardHasData('efficiencyEnergy', context(status, 'bev'))).toBe(false)
    expect(hasEnergyEfficiency(context(status, 'bev'))).toBe(false)
    // A hybrid's counter holds fuel and is not checked this way.
    expect(cardHasData('efficiencyEnergy', context(status, 'hev'))).toBe(true)
  })

  // Issue #570: a plug-in hybrid's counters come on MG's nominal 72.5 kWh pack.
  it('hides the kWh cards of a plug-in hybrid until its pack size is configured', () => {
    const status = {
      powerUsageOfDay: 68.8,
      powerUsageSinceLastCharge: 68.8,
      mileageOfTheDay: 120,
      mileageSinceLastCharge: 120,
    }
    const unknownPack = counterScale('phev', null, 72.5)
    const configured = counterScale('phev', 23, 72.5)

    for (const id of ['efficiencyEnergy', 'efficiencySinceCharge'] as const) {
      expect(cardHasData(id, context(status, 'phev', null, false, unknownPack))).toBe(false)
      expect(cardHasData(id, context(status, 'phev', null, false, configured))).toBe(true)
    }
    expect(hasEnergyEfficiency(context(status, 'phev', null, false, unknownPack))).toBe(false)
  })

  it('needs a trip with recorded speeds for the top speed card', () => {
    expect(cardHasData('topSpeed', context({}, 'bev', null))).toBe(false)
    expect(cardHasData('topSpeed', context({}, 'bev', tripSummary({ maxSpeedKmh: null })))).toBe(
      false,
    )
    expect(cardHasData('topSpeed', context({}, 'bev', tripSummary({ maxSpeedKmh: 88 })))).toBe(true)
  })
})

describe('defaultCards', () => {
  it('covers every registered card exactly once', () => {
    const ids = defaultCards('phev').map((c) => c.id)
    expect([...ids].sort()).toEqual([...ALL_CARD_IDS].sort())
  })

  it('puts visible cards before hidden ones', () => {
    const visibility = defaultCards('bev').map((c) => c.visible)
    expect(visibility).toEqual([...visibility].sort((a, b) => Number(b) - Number(a)))
  })

  const PLUG_IN_CARDS: CardId[] = [
    'charging',
    'efficiencyCharge',
    'efficiencySinceCharge',
    'remainingCharge',
    'chargingSession',
    'batteryHeating',
    'electricRange',
  ]

  it.each<[VehicleType, CardId[], CardId[]]>([
    ['hev', ['fuelLevel', 'fuelRange'], PLUG_IN_CARDS],
    ['phev', ['fuelLevel', 'fuelRange', ...PLUG_IN_CARDS], []],
    ['bev', ['activeTrip', ...PLUG_IN_CARDS], ['fuelLevel', 'fuelRange']],
    ['unknown', ['fuelLevel'], ['charging']],
  ])('shows and hides the drivetrain-dependent cards for %s', (type, shown, hidden) => {
    const visible = defaultCards(type)
      .filter((c) => c.visible)
      .map((c) => c.id)

    for (const id of shown) expect(visible).toContain(id)
    for (const id of hidden) expect(visible).not.toContain(id)
  })

  it.each<VehicleType>(['hev', 'phev', 'bev', 'unknown'])(
    'leaves speed off for %s, since the overview gauge already shows it',
    (type) => {
      expect(defaultCards(type).find((c) => c.id === 'speed')!.visible).toBe(false)
    },
  )
})
