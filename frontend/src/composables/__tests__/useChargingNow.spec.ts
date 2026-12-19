import { describe, it, expect, vi, beforeEach } from 'vitest'
import { defineComponent, h, nextTick, type ComputedRef } from 'vue'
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
import { useChargingNow, type ChargingNow } from '../useChargingNow'

vi.mock('@/services/vehicleApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/services/vehicleApi')>()),
  vehicleApi: { chargeSessions: vi.fn<() => Promise<ChargeSession[]>>() },
}))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

// Every field the composable reads, a BEV charging on AC unless a spec says otherwise.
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

const finished = {
  startedAt: '2026-12-17T10:00:00Z',
  endedAt: '2026-12-17T12:00:00Z',
  startSocPercent: 40,
  endSocPercent: 100,
  chargingType: 'AC',
  startBatteryKwh: 29,
  endBatteryKwh: 72,
  maxPowerKw: 11.2,
} as ChargeSession

async function render(snapshot: TelemetrySnapshot | null) {
  const store = useVehicleStore()
  store.vehicles = [{ vin: 'FAKEVN00000000001' } as Vehicle]
  store.currentStatus = snapshot
  let charge!: ComputedRef<ChargingNow | null>
  mount(
    defineComponent({
      setup() {
        charge = useChargingNow()
        return () => h('div')
      },
    }),
    { global: { plugins: [i18n] } },
  )
  await flushPromises()
  return { store, charge }
}

describe('useChargingNow', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    useUiSettingsStore().units = { ...METRIC_UNITS }
    useUiSettingsStore().vehicleTypeOverride = 'bev'
    vi.mocked(vehicleApi.chargeSessions).mockReset().mockResolvedValue([])
  })

  it('gives the charge under way: level, target, power, kind, time left and range', async () => {
    const { charge } = await render(status())
    expect(charge.value).toMatchObject({
      state: 'charging',
      title: 'Charging now',
      socPercent: 62,
      targetPercent: 80,
      progress: 62 / 80,
      power: { value: '11.2', unit: 'kW' },
      kind: 'AC',
      remaining: '48 min',
      range: { value: '268', unit: 'km' },
    })
    expect(charge.value?.readyAt).not.toBeNull()
  })

  it('measures the way to a full battery when the car sets no target', async () => {
    const { charge } = await render(status({ socTargetPercent: null }))
    expect(charge.value?.progress).toBeCloseTo(0.62)
  })

  it('has no progress without a level', async () => {
    const { charge } = await render(status({ evSocPercent: null }))
    expect(charge.value?.progress).toBeNull()
  })

  it('reads AC from the onboard charger when the car reports no kind of charge', async () => {
    const { charge } = await render(status({ chargingType: '0' }))
    expect(charge.value?.kind).toBe('AC')
  })

  it("takes a DC charge's power from the battery, as it bypasses the onboard charger", async () => {
    const { charge } = await render(
      status({ chargingType: 'DC', obcPowerSinglePhase: 0, hvPower: -75 }),
    )
    expect(charge.value?.power).toEqual({ value: '75.0', unit: 'kW' })
    expect(charge.value?.kind).toBe('DC')
  })

  it('does not call a charge AC from the battery alone when the car names no kind', async () => {
    const { charge } = await render(
      status({ chargingType: '0', obcPowerSinglePhase: 0, hvPower: -75 }),
    )
    expect(charge.value?.power).toEqual({ value: '75.0', unit: 'kW' })
    expect(charge.value?.kind).toBeNull()
  })

  it('is null while the cable is out, and asks the charge history nothing', async () => {
    const { charge } = await render(status({ isCharging: false, chargerConnected: false }))
    expect(charge.value).toBeNull()
    expect(vehicleApi.chargeSessions).not.toHaveBeenCalled()
  })

  it('is null for a car that does not plug in', async () => {
    useUiSettingsStore().vehicleTypeOverride = 'hev'
    const { charge } = await render(status())
    expect(charge.value).toBeNull()
  })

  it('is null before the car has reported', async () => {
    const { charge } = await render(null)
    expect(charge.value).toBeNull()
  })

  it('adds what the charge under way has taken in', async () => {
    vi.mocked(vehicleApi.chargeSessions).mockResolvedValue([
      { ...finished, endedAt: null, endSocPercent: 62, endBatteryKwh: 45 },
    ])
    const { charge } = await render(status({ hvTotalCapacityKwh: 72.5 }))
    expect(charge.value?.added).toEqual({ value: '16.0', unit: 'kWh' })
  })

  it('says nothing was added by a charge that has only just started', async () => {
    vi.mocked(vehicleApi.chargeSessions).mockResolvedValue([
      { ...finished, endedAt: null, endSocPercent: 40, endBatteryKwh: 29 },
    ])
    const { charge } = await render(status({ hvTotalCapacityKwh: 72.5 }))
    expect(charge.value?.added).toBeNull()
  })

  it('asks the charge history again at most once a minute of readings', async () => {
    const { store } = await render(status())
    expect(vehicleApi.chargeSessions).toHaveBeenCalledTimes(1)

    store.currentStatus = status({ recordedAt: '2099-01-01T12:00:40Z' })
    await flushPromises()
    expect(vehicleApi.chargeSessions).toHaveBeenCalledTimes(1)

    store.currentStatus = status({ recordedAt: '2099-01-01T12:01:05Z' })
    await flushPromises()
    expect(vehicleApi.chargeSessions).toHaveBeenCalledTimes(2)
  })

  it('asks again at once when the charge stops, within the same minute', async () => {
    vi.mocked(vehicleApi.chargeSessions).mockResolvedValue([finished])
    const { store, charge } = await render(status())

    store.currentStatus = status({
      recordedAt: '2099-01-01T12:00:20Z',
      isCharging: false,
      evSocPercent: 100,
      socTargetPercent: 100,
    })
    await nextTick()
    await flushPromises()
    expect(vehicleApi.chargeSessions).toHaveBeenCalledTimes(2)
    expect(charge.value?.state).toBe('complete')
  })
})

describe('useChargingNow once the charge has stopped', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    useUiSettingsStore().units = { ...METRIC_UNITS }
    useUiSettingsStore().vehicleTypeOverride = 'bev'
    vi.mocked(vehicleApi.chargeSessions).mockReset().mockResolvedValue([finished])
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

  it('is complete at the target, with what the last charge added and no power or time', async () => {
    const { charge } = await render(done())
    expect(charge.value).toMatchObject({
      state: 'complete',
      title: 'Charge complete, plugged in',
      progress: 1,
      power: null,
      kind: null,
      remaining: null,
      readyAt: null,
      added: { value: '43.0', unit: 'kWh' },
    })
  })

  it('does not count a charge still open as what a stopped car took in', async () => {
    vi.mocked(vehicleApi.chargeSessions).mockResolvedValue([{ ...finished, endedAt: null }])
    const { charge } = await render(done())
    expect(charge.value?.added).toBeNull()
  })

  it('is idle while plugged in below its target', async () => {
    const { charge } = await render(done({ evSocPercent: 62, socTargetPercent: 80 }))
    expect(charge.value?.state).toBe('idle')
    expect(charge.value?.title).toBe('Plugged in, not charging')
    expect(charge.value?.progress).toBeCloseTo(62 / 80)
  })
})
