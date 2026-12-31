import { describe, it, expect, vi, beforeEach } from 'vitest'
import { mount, shallowMount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en'
import type { DailyStat, TelemetrySnapshot } from '@/services/vehicleApi'
import { trip } from '@/services/__tests__/tripFixtures'
import { localDateKey } from '@/utils/dates'
import { ALL_CARD_IDS, type CardId } from '@/cards/registry'
import { useVehicleStore } from '@/stores/vehicle'
import { useUiSettingsStore } from '@/stores/settingsUi'
import type { VehicleType } from '@/stores/vehicle'
import { METRIC_UNITS } from '@/utils/units'
import DashboardCardContent from '../DashboardCardContent.vue'

vi.mock('vue-router', () => ({ useRouter: () => ({ push: vi.fn<(to: unknown) => void>() }) }))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

// Renders what the plain status card is given, so a spec can read it back.
const StatusCardStub = {
  name: 'StatusCard',
  props: ['icon', 'label', 'value', 'unit', 'variant'],
  template:
    '<div class="status-card-stub" :data-variant="variant" :data-icon="icon">{{ label }}|{{ value }}|{{ unit }}</div>',
}

// What the cards with a component of their own are handed: null on a car that does not report it.
const READINGS_HANDED_ON = [
  'batteryHeating',
  'batteryHeatingScheduleMode',
  'batteryHeatingScheduleStartTime',
  'batteryVoltage',
  'bmsChargeStatus',
  'bonnetOpen',
  'chargeCurrentLimit',
  'chargerConnected',
  'chargingCableLock',
  'chargingLastEndAt',
  'chargingLastStartAt',
  'chargingScheduleEndTime',
  'chargingScheduleMode',
  'chargingScheduleStartTime',
  'chargingType',
  'climateMode',
  'climateOn',
  'driverDoorOpen',
  'driverWindowOpen',
  'exteriorTemperature',
  'exteriorTemperatureUnmeasured',
  'heatedSeatFrontLeft',
  'heatedSeatFrontRight',
  'hvBatteryActive',
  'hvCurrent',
  'hvPower',
  'hvVoltage',
  'interiorTemperature',
  'isCharging',
  'isLocked',
  'lightsDippedBeam',
  'lightsMainBeam',
  'lightsSide',
  'obcPowerSinglePhase',
  'obcPowerThreePhase',
  'passengerDoorOpen',
  'passengerWindowOpen',
  'powerUsageSinceLastCharge',
  'powerUsageSinceLastChargeCalculated',
  'rearLeftDoorOpen',
  'rearLeftWindowOpen',
  'rearRightDoorOpen',
  'rearRightWindowOpen',
  'rearWindowDefroster',
  'remainingChargingTime',
  'remoteTemperature',
  'socTargetPercent',
  'steeringWheelHeating',
  'trunkOpen',
] as const satisfies readonly (keyof TelemetrySnapshot)[]

// The fields the simple cards read, all empty unless a spec fills them in.
function status(values: Partial<TelemetrySnapshot> = {}): TelemetrySnapshot {
  return {
    ...Object.fromEntries(READINGS_HANDED_ON.map((reading) => [reading, null])),
    fuelLevelPercent: null,
    fuelRangeKm: null,
    evSocPercent: null,
    electricRangeKm: null,
    isCharging: null,
    odometerKm: null,
    batteryVoltage: null,
    sunRoofOpen: null,
    mileageOfTheDay: null,
    powerUsageOfDay: null,
    mileageSinceLastCharge: null,
    speed: null,
    remainingChargingTime: null,
    currentJourneyDistance: null,
    ...values,
  } as TelemetrySnapshot
}

function render(cardId: CardId, snapshot: TelemetrySnapshot | null, type: VehicleType = 'bev') {
  useUiSettingsStore().vehicleTypeOverride = type
  useVehicleStore().currentStatus = snapshot
  const wrapper = mount(DashboardCardContent, {
    props: { cardId },
    global: { plugins: [i18n], stubs: { StatusCard: StatusCardStub, FontAwesomeIcon: true } },
  })
  const card = wrapper.find('.status-card-stub')
  return {
    wrapper,
    text: card.exists() ? card.text() : null,
    variant: card.exists() ? card.attributes('data-variant') : undefined,
    icon: card.exists() ? card.attributes('data-icon') : undefined,
  }
}

describe('DashboardCardContent', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    useUiSettingsStore().units = { ...METRIC_UNITS }
  })

  it('renders nothing before the first status arrives', () => {
    expect(render('fuelLevel', null).wrapper.html()).toBe('<!--v-if-->')
  })

  // A card in the registry without a component would leave a hole in the grid.
  it.each(ALL_CARD_IDS)('draws something for the %s card on a car that reports it', (cardId) => {
    useUiSettingsStore().vehicleTypeOverride = 'bev'
    const store = useVehicleStore()
    store.currentStatus = status({
      fuelLevelPercent: 50,
      fuelRangeKm: 400,
      evSocPercent: 60,
      electricRangeKm: 40,
      isCharging: false,
      odometerKm: 1200,
      sunRoofOpen: false,
      mileageOfTheDay: 20,
      powerUsageOfDay: 3,
      mileageSinceLastCharge: 30,
      powerUsageSinceLastCharge: 5,
      speed: 0,
      remainingChargingTime: 30,
      hvTotalCapacityKwh: 20,
      hvSocKwh: 12,
    })
    store.latestTrip = trip({ maxSpeedKmh: 90 })

    const wrapper = shallowMount(DashboardCardContent, {
      props: { cardId },
      global: { plugins: [i18n] },
    })

    expect(wrapper.html()).toMatch(/-stub/)
  })

  it('shows the fuel level as a whole percentage', () => {
    expect(render('fuelLevel', status({ fuelLevelPercent: 47.6 }), 'hev').text).toBe(
      `${en.vehicle.fuel}|48|%`,
    )
  })

  it('warns about a 12V battery held below its warning level, not about one dip', () => {
    const variant = (batteryVoltageSustained?: number) =>
      render('battery12v', status({ batteryVoltage: 11.8, batteryVoltageSustained })).variant
    expect(variant(11.8)).toBe('warning')
    expect(variant(12.1)).toBe('success')
    expect(variant()).toBe('success')
  })

  it('shows the odometer in whole kilometres', () => {
    expect(render('odometer', status({ odometerKm: 12345.6 })).text).toBe(
      `${en.vehicle.odometer}|12,346|km`,
    )
  })

  describe('efficiency', () => {
    it('is energy per kilometre on a plug-in car', () => {
      const card = render(
        'efficiencyRatio',
        status({ powerUsageOfDay: 3, mileageOfTheDay: 20 }),
        'bev',
      )

      expect(card.text).toBe(`${en.vehicle.efficiency.efficiency}|15.0|kWh/100 km`)
    })

    // Issue #551: a ZS EV that charged during an 82 km day showed 118.1 kWh and 144.1 kWh/100 km
    // on the dashboard, against 17.9 kWh and 21.8 kWh/100 km on the statistics page.
    it("uses today's statistics when the car's day counter does not hold up", () => {
      useVehicleStore().todayStat = {
        date: localDateKey(new Date()),
        sinceChargeTotal: 17.9,
        counterUnbacked: true,
      } as DailyStat
      const snapshot = status({
        powerUsageOfDay: 118.1,
        powerUsageSinceLastCharge: 8.2,
        mileageOfTheDay: 82,
        chargingLastEndAt: new Date().toISOString(),
      })

      expect(render('efficiencyEnergy', snapshot, 'bev').text).toBe(
        `${en.vehicle.efficiency.todayEnergy}|17.9|${en.common.kwh}`,
      )
      expect(render('efficiencyRatio', snapshot, 'bev').text).toBe(
        `${en.vehicle.efficiency.efficiency}|21.8|kWh/100 km`,
      )
    })

    // The API works the distance out from the odometer for a car that does not report it, and says
    // so: it is shown approximate, where the car's own figure is not.
    it('shows the distance since the last charge as the car reports it', () => {
      const card = render('efficiencyCharge', status({ mileageSinceLastCharge: 46 }), 'bev')

      expect(card.text).toBe(`${en.vehicle.efficiency.sinceCharge}|46.0|km`)
    })

    it('shows a distance the API worked out as approximate', () => {
      const card = render(
        'efficiencyCharge',
        status({ mileageSinceLastCharge: 46, mileageSinceLastChargeCalculated: true }),
        'bev',
      )

      expect(card.text).toBe(`${en.vehicle.efficiency.sinceCharge}|≈ 46.0|km`)
    })

    // An MG4 EV Urban counts nothing itself: every figure of the day and the charge is worked out.
    it.each([
      ['efficiencyDistance', `${en.vehicle.efficiency.todayDistance}|≈ 40.0|km`],
      ['efficiencyEnergy', `${en.vehicle.efficiency.todayEnergy}|≈ 6.0|kWh`],
      ['efficiencyRatio', `${en.vehicle.efficiency.efficiency}|≈ 15.0|kWh/100 km`],
      ['efficiencySinceCharge', `${en.vehicle.efficiency.efficiencySinceCharge}|≈ 16.0|kWh/100 km`],
    ] as const)('shows %s as approximate where the API worked it out', (id, text) => {
      const card = render(
        id,
        status({
          mileageOfTheDay: 40,
          mileageOfTheDayCalculated: true,
          powerUsageOfDay: 6,
          powerUsageOfDayCalculated: true,
          mileageSinceLastCharge: 10,
          mileageSinceLastChargeCalculated: true,
          powerUsageSinceLastCharge: 1.6,
          powerUsageSinceLastChargeCalculated: true,
        }),
        'bev',
      )

      expect(card.text).toBe(text)
    })

    // #570: an HS that reports its rated range has it worked out from the state of charge.
    it('shows an electric range the API estimated as approximate', () => {
      const card = render(
        'electricRange',
        status({ electricRangeKm: 21, electricRangeEstimated: true }),
        'phev',
      )

      expect(card.text).toBe(`${en.vehicle.electricRange}|≈ 21|km`)
    })

    it('shows a calculated distance of nothing as nothing, not as approximately nothing', () => {
      const card = render(
        'efficiencyCharge',
        status({ mileageSinceLastCharge: null, mileageSinceLastChargeCalculated: true }),
        'bev',
      )

      expect(card.text).toBeNull()
    })

    // The energy counter is the car's own and starts where the car says; the distance GarageStack
    // worked out starts where GarageStack found a charge. The two are not the same driving.
    it("does not divide the car's energy counter by a distance that was worked out", () => {
      const card = render(
        'efficiencySinceCharge',
        status({
          powerUsageSinceLastCharge: 11.12,
          mileageSinceLastCharge: 46,
          mileageSinceLastChargeCalculated: true,
        }),
        'bev',
      )

      expect(card.text).toBeNull()
    })

    it('is also shown since the last charge, off the since-last-charge counters', () => {
      const card = render(
        'efficiencySinceCharge',
        status({ powerUsageSinceLastCharge: 11.12, mileageSinceLastCharge: 46 }),
        'bev',
      )

      expect(card.text).toBe(`${en.vehicle.efficiency.efficiencySinceCharge}|24.2|kWh/100 km`)
    })

    // A plain hybrid's energy counter holds fuel (1/100 L), so the same fields read as L/100 km.
    it('is measured fuel consumption on a hybrid', () => {
      const card = render(
        'efficiencyRatio',
        status({ powerUsageOfDay: 120, mileageOfTheDay: 20 }),
        'hev',
      )

      expect(card.text).toBe(`${en.vehicle.efficiency.consumption}|6.0|L/100 km`)
    })

    it('is approximate on a hybrid whose distance the API worked out', () => {
      const card = render(
        'efficiencyRatio',
        status({ powerUsageOfDay: 120, mileageOfTheDay: 20, mileageOfTheDayCalculated: true }),
        'hev',
      )

      expect(card.text).toBe(`${en.vehicle.efficiency.consumption}|≈ 6.0|L/100 km`)
    })

    it('falls back to the range computer on a hybrid that has not driven today', () => {
      const card = render(
        'efficiencyRatio',
        status({ fuelRangeKm: 500, fuelLevelPercent: 50 }),
        'hev',
      )

      expect(card.text).toContain(en.vehicle.efficiency.fuelEconomy)
      expect(card.icon).toBe('gas-pump')
    })
  })

  it('names the energy used today in litres of fuel on a hybrid', () => {
    const card = render('efficiencyEnergy', status({ powerUsageOfDay: 150 }), 'hev')

    expect(card.text).toBe(`${en.vehicle.efficiency.todayFuel}|1.5|L`)
    expect(card.icon).toBe('gas-pump')
  })
})
