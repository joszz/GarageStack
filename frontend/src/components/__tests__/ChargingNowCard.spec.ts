import { describe, it, expect, vi, beforeEach } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import {
  vehicleApi,
  type ChargeSession,
  type TelemetrySnapshot,
  type Vehicle,
} from '@/services/vehicleApi'
import { useVehicleStore } from '@/stores/vehicle'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { METRIC_UNITS } from '@/utils/units'
import ChargingNowCard from '../ChargingNowCard.vue'

vi.mock('@/services/vehicleApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/services/vehicleApi')>()),
  vehicleApi: {
    chargeSessions: vi.fn<() => Promise<ChargeSession[]>>(),
    chargePower: vi.fn<() => Promise<never[]>>(),
  },
}))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
const global = {
  plugins: [i18n],
  stubs: {
    DetailModal: {
      props: ['open'],
      template: '<div v-if="open" class="modal-stub"><slot /></div>',
    },
    ChargingNowDetails: { template: '<div class="details-stub" />' },
    FontAwesomeIcon: true,
  },
}

// Every field the card reads, empty unless a spec fills it in.
function status(values: Partial<TelemetrySnapshot> = {}): TelemetrySnapshot {
  return {
    recordedAt: '2099-01-01T12:00:00Z',
    isCharging: true,
    evSocPercent: 62,
    socTargetPercent: 80,
    chargingType: 'AC',
    obcPowerSinglePhase: 11.2,
    obcPowerThreePhase: null,
    hvPower: null,
    remainingChargingTime: 48,
    electricRangeKm: 268,
    hvSocKwh: null,
    hvTotalCapacityKwh: null,
    bmsChargeStatus: null,
    ...values,
  } as TelemetrySnapshot
}

function render(snapshot: TelemetrySnapshot) {
  const store = useVehicleStore()
  store.vehicles = [{ vin: 'FAKEVN00000000001' } as Vehicle]
  store.currentStatus = snapshot
  return mount(ChargingNowCard, { global })
}

describe('ChargingNowCard', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    useUiSettingsStore().units = { ...METRIC_UNITS }
    useUiSettingsStore().vehicleTypeOverride = 'bev'
    vi.mocked(vehicleApi.chargeSessions).mockReset().mockResolvedValue([])
  })

  it('shows the charge level, its target and the kind of charge', async () => {
    const wrapper = render(status())
    await flushPromises()
    expect(wrapper.find('.charging-now__percent').text()).toBe('62%')
    expect(wrapper.find('.charging-now__target').text()).toBe('Target 80%')
    expect(wrapper.find('.badge').text()).toBe('AC')
  })

  it('reads AC from the onboard charger when the car reports no kind of charge', async () => {
    const wrapper = render(status({ chargingType: '0' }))
    await flushPromises()
    expect(wrapper.find('.badge').text()).toBe('AC')
  })

  it('shows no kind when the car says none and the onboard charger is idle', async () => {
    const wrapper = render(status({ chargingType: '0', obcPowerSinglePhase: 0 }))
    await flushPromises()
    expect(wrapper.find('.badge').exists()).toBe(false)
  })

  it('draws the charge and the target on the bar', async () => {
    const wrapper = render(status())
    await flushPromises()
    const bar = wrapper.find('.charging-now__bar')
    expect(bar.attributes('aria-valuenow')).toBe('62')
    expect(wrapper.find('.charging-now__bar-fill').attributes('width')).toBe('62')
    expect(wrapper.find('.charging-now__bar-target').attributes('x')).toBe('79.5')
  })

  it('marks no target on the bar when the target is a full battery', async () => {
    const wrapper = render(status({ socTargetPercent: 100 }))
    await flushPromises()
    expect(wrapper.find('.charging-now__target').text()).toBe('Target 100%')
    expect(wrapper.find('.charging-now__bar-target').exists()).toBe(false)
  })

  it('shows what is left and when it will be done', async () => {
    const wrapper = render(status())
    await flushPromises()
    expect(wrapper.find('.charging-now__ready').text()).toMatch(/^Ready at\s+\S+/)
    const values = wrapper.findAll('.charging-now__stat').map((s) => s.text())
    expect(values).toContain('Remaining 48 min')
    expect(values).toContain('Power 11.2 kW')
    expect(values).toContain('Range 268 km')
  })

  it('shows only what the car reports, in a grid sized to it', async () => {
    const wrapper = render(
      status({ electricRangeKm: null, remainingChargingTime: null, socTargetPercent: null }),
    )
    await flushPromises()
    expect(wrapper.findAll('.charging-now__stat')).toHaveLength(1)
    expect(wrapper.find('.charging-now__grid').classes()).toContain('charging-now__grid--1')
    expect(wrapper.find('.charging-now__target').exists()).toBe(false)
    expect(wrapper.find('.charging-now__ready').exists()).toBe(false)
    expect(wrapper.find('.charging-now__bar-target').exists()).toBe(false)
  })

  it('sizes the grid by how many figures there are', async () => {
    const wrapper = render(status())
    await flushPromises()
    // Power, time left and range: three.
    expect(wrapper.find('.charging-now__grid').classes()).toContain('charging-now__grid--3')
  })

  it('adds the energy taken in so far once the charge history has the session', async () => {
    vi.mocked(vehicleApi.chargeSessions).mockResolvedValue([
      {
        startedAt: '2026-12-17T10:00:00Z',
        endedAt: null,
        startSocPercent: 40,
        endSocPercent: 62,
        chargingType: 'AC',
        startBatteryKwh: 29,
        endBatteryKwh: 45,
        maxPowerKw: 11.2,
      } as ChargeSession,
    ])
    const wrapper = render(status({ hvTotalCapacityKwh: 72.5 }))
    await flushPromises()
    expect(wrapper.findAll('.charging-now__stat').map((s) => s.text())).toContain('Added 16.0 kWh')
  })

  it('leaves out the bar and the level when the car reports no charge level', async () => {
    const wrapper = render(status({ evSocPercent: null }))
    await flushPromises()
    expect(wrapper.find('.charging-now__bar').exists()).toBe(false)
    expect(wrapper.find('.charging-now__percent').exists()).toBe(false)
  })

  it('opens the details on a click, and on Enter', async () => {
    const wrapper = render(status())
    await flushPromises()
    expect(wrapper.find('.modal-stub').exists()).toBe(false)
    await wrapper.find('.charging-now').trigger('click')
    expect(wrapper.find('.modal-stub').exists()).toBe(true)
    expect(wrapper.find('.charging-now').attributes('role')).toBe('button')
    expect(wrapper.find('.charging-now').attributes('tabindex')).toBe('0')

    const again = render(status())
    await again.find('.charging-now').trigger('keydown.enter')
    expect(again.find('.modal-stub').exists()).toBe(true)
  })
})
