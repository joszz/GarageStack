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
    chargerConnected: true,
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

  it('breathes green, with its charging title, while the car charges', async () => {
    const wrapper = render(status())
    await flushPromises()
    expect(wrapper.find('.charging-now').classes()).toContain('charging-now--charging')
    expect(wrapper.find('.charging-now__title').text()).toBe('Charging now')
  })
})

describe('ChargingNowCard once the charge has stopped', () => {
  const finishedSession = {
    startedAt: '2026-12-17T10:00:00Z',
    endedAt: '2026-12-17T12:00:00Z',
    startSocPercent: 40,
    endSocPercent: 100,
    chargingType: 'AC',
    startBatteryKwh: 29,
    endBatteryKwh: 72,
    maxPowerKw: 11.2,
  } as ChargeSession

  beforeEach(() => {
    setActivePinia(createPinia())
    useUiSettingsStore().units = { ...METRIC_UNITS }
    useUiSettingsStore().vehicleTypeOverride = 'bev'
    vi.mocked(vehicleApi.chargeSessions).mockReset().mockResolvedValue([finishedSession])
  })

  const done = (values: Partial<TelemetrySnapshot> = {}) =>
    status({
      isCharging: false,
      evSocPercent: 100,
      socTargetPercent: 100,
      remainingChargingTime: 0,
      obcPowerSinglePhase: 0,
      hvTotalCapacityKwh: 72.5,
      ...values,
    })

  it('is still and says the charge is complete at the target', async () => {
    const wrapper = render(done())
    await flushPromises()
    expect(wrapper.find('.charging-now').classes()).toContain('charging-now--complete')
    expect(wrapper.find('.charging-now').classes()).not.toContain('charging-now--charging')
    expect(wrapper.find('.charging-now__title').text()).toBe('Charge complete, plugged in')
    expect(wrapper.find('.charging-now__percent').text()).toBe('100%')
    expect(wrapper.find('.charging-now__ready').exists()).toBe(false)
    expect(wrapper.find('.badge').exists()).toBe(false)
  })

  it('keeps all four figures, with a dash for what is not happening', async () => {
    const wrapper = render(done())
    await flushPromises()
    const stats = wrapper.findAll('.charging-now__stat').map((s) => s.text())
    expect(stats).toEqual(['Power \u2013', 'Remaining \u2013', 'Added 43.0 kWh', 'Range 268 km'])
    expect(wrapper.find('.charging-now__grid').classes()).toContain('charging-now__grid--4')
  })

  it('shows a dash for the energy added when there is no charge in the history', async () => {
    vi.mocked(vehicleApi.chargeSessions).mockResolvedValue([])
    const wrapper = render(done())
    await flushPromises()
    expect(wrapper.findAll('.charging-now__stat').map((s) => s.text())).toContain('Added \u2013')
  })

  it('does not count a charge under way as the energy added to a stopped car', async () => {
    vi.mocked(vehicleApi.chargeSessions).mockResolvedValue([
      { ...finishedSession, endedAt: null } as ChargeSession,
    ])
    const wrapper = render(done())
    await flushPromises()
    expect(wrapper.findAll('.charging-now__stat').map((s) => s.text())).toContain('Added \u2013')
  })

  it('says it is plugged in and not charging when the battery is below its target', async () => {
    const wrapper = render(done({ evSocPercent: 62, socTargetPercent: 80 }))
    await flushPromises()
    expect(wrapper.find('.charging-now').classes()).toContain('charging-now--idle')
    expect(wrapper.find('.charging-now__title').text()).toBe('Plugged in, not charging')
    expect(wrapper.find('.charging-now__target').text()).toBe('Target 80%')
  })

  it('opens the details like the charging card does', async () => {
    const wrapper = render(done())
    await flushPromises()
    await wrapper.find('.charging-now').trigger('click')
    expect(wrapper.find('.modal-stub').exists()).toBe(true)
  })
})

describe('ChargingNowCard details', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    useUiSettingsStore().units = { ...METRIC_UNITS }
    useUiSettingsStore().vehicleTypeOverride = 'bev'
    vi.mocked(vehicleApi.chargeSessions).mockReset().mockResolvedValue([])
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
