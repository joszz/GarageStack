import { describe, it, expect, vi, beforeEach } from 'vitest'
import { ref } from 'vue'
import { flushPromises, mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import { createPinia, setActivePinia } from 'pinia'
import en from '@/locales/en.json'
import type { SendOptions } from '@/composables/useVehicleCommand'
import { vehicleApi, type ChargeSession, type TelemetrySnapshot } from '@/services/vehicleApi'
import { resetConnection } from '@/composables/useConnection'
import type { ChargingNow } from '@/composables/useChargingNow'
import ChargingNowDetails from '../ChargingNowDetails.vue'

const send =
  vi.fn<
    (vin: string | null, command: string, value: string, options?: SendOptions) => Promise<boolean>
  >()

vi.mock('@/composables/useVehicleCommand', () => ({
  useVehicleCommand: () => ({
    sending: ref(null),
    lastResult: ref(null),
    isPending: () => false,
    pendingState: () => null,
    send,
  }),
}))

vi.mock('@/services/vehicleApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/services/vehicleApi')>()),
  vehicleApi: { chargePower: vi.fn<() => Promise<unknown[]>>() },
}))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
const global = {
  plugins: [i18n],
  stubs: { FontAwesomeIcon: true, StatsChartCard: { template: '<div class="chart-stub" />' } },
}
const VIN = 'FAKEVN00000000001'

const session = {
  startedAt: '2026-12-17T10:00:00Z',
  endedAt: null,
  maxPowerKw: 11.2,
} as ChargeSession

function mountDetails(values: Partial<ChargingNow> = {}) {
  const charge: ChargingNow = {
    state: 'charging',
    title: 'Charging now',
    socPercent: 62,
    targetPercent: 80,
    progress: 0.6,
    power: null,
    kind: null,
    remaining: null,
    readyAt: null,
    added: null,
    range: null,
    session,
    storedKwh: 45,
    bmsChargeStatus: null,
    ...values,
  }
  return mount(ChargingNowDetails, { props: { vin: VIN, charge }, global })
}

describe('ChargingNowDetails', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
    resetConnection()
    vi.mocked(vehicleApi.chargePower).mockResolvedValue([])
  })

  it('lists the figures the session and the car give', async () => {
    const wrapper = mountDetails()
    await flushPromises()
    const text = wrapper.find('.detail-figures').text()
    expect(text).toContain(en.vehicle.chargingNow.started)
    expect(text).toContain('45.0kWh')
    expect(text).toContain('11.2kW')
  })

  it('lists what the charge added and the range, which the overview has no room for', async () => {
    const wrapper = mountDetails({
      added: { value: '16.0', unit: 'kWh' },
      range: { value: '268', unit: 'km' },
    })
    await flushPromises()
    const text = wrapper.find('.detail-figures').text()
    expect(text).toContain(en.vehicle.chargingNow.added)
    expect(text).toContain('16.0kWh')
    expect(text).toContain('268km')
  })

  it('leaves out what is not known', async () => {
    const wrapper = mountDetails({ session: null, storedKwh: null })
    await flushPromises()
    expect(wrapper.find('.detail-figures').exists()).toBe(false)
  })

  it('says so when the car reported no power during the charge', async () => {
    const wrapper = mountDetails()
    await flushPromises()
    expect(wrapper.text()).toContain(en.chargeHistory.noPowerData)
  })

  it('asks for the power curve of the session in progress', async () => {
    mountDetails()
    await flushPromises()
    expect(vehicleApi.chargePower).toHaveBeenCalledWith(VIN, session.startedAt, undefined)
  })

  it('names the stop button for what it does', async () => {
    const wrapper = mountDetails()
    await flushPromises()
    expect(wrapper.findAll('button').map((b) => b.text())).toContain(en.vehicle.chargingNow.stop)
  })

  it('offers no stop button when the car is not charging', async () => {
    const wrapper = mountDetails({ state: 'complete' })
    await flushPromises()
    expect(wrapper.findAll('button').map((b) => b.text())).not.toContain(
      en.vehicle.chargingNow.stop,
    )
  })

  it('takes the length of a charge that has ended from its end, not from now', async () => {
    const wrapper = mountDetails({
      state: 'complete',
      session: { ...session, endedAt: '2026-12-17T11:30:00Z' },
    })
    await flushPromises()
    expect(wrapper.find('.detail-figures').text()).toContain('1h 30m')
  })

  it('stops the charge, taken as done once the car says it is not charging', async () => {
    const wrapper = mountDetails()
    await flushPromises()
    await wrapper
      .findAll('button')
      .find((b) => b.text() === en.vehicle.chargingNow.stop)
      ?.trigger('click')
    // A first click asks to confirm: a second one sends.
    await wrapper
      .findAll('button')
      .find((b) => b.text() === en.control.confirmStopCharging)
      ?.trigger('click')

    expect(send).toHaveBeenCalledTimes(1)
    expect(send.mock.lastCall?.slice(0, 3)).toEqual([VIN, 'charging', 'false'])
    expect(send.mock.lastCall?.[3]?.isConfirmed?.({ isCharging: false } as TelemetrySnapshot)).toBe(
      true,
    )
    expect(send.mock.lastCall?.[3]?.isConfirmed?.({ isCharging: true } as TelemetrySnapshot)).toBe(
      false,
    )
  })
})
