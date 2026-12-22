import { beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h, ref } from 'vue'
import { flushPromises, mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import { vehicleApi, type ChargeSession } from '@/services/vehicleApi'
import { useOngoingChargeSession } from '../useOngoingChargeSession'

vi.mock('@/services/vehicleApi', () => ({
  vehicleApi: {
    chargeSessions: vi.fn<(vin: string, from?: string, to?: string) => Promise<ChargeSession[]>>(),
  },
}))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
const VIN = 'FAKEVN00000000001'

function session(startedAt: string, endedAt: string | null): ChargeSession {
  return {
    startedAt,
    endedAt,
    startSocPercent: 40,
    endSocPercent: 62,
    chargingType: 'AC',
    odometerKm: 10000,
    latitude: null,
    longitude: null,
    startBatteryKwh: null,
    endBatteryKwh: null,
    batteryEnergyGainedKwh: null,
    maxPowerKw: 7.2,
  } as ChargeSession
}

function mountOngoing(vin: string | null) {
  const car = ref<string | null>(vin)
  const reading = ref('first')
  let ongoing: ReturnType<typeof useOngoingChargeSession> | undefined
  mount(
    defineComponent({
      setup() {
        ongoing = useOngoingChargeSession(car, reading)
        return () => h('div')
      },
    }),
    { global: { plugins: [i18n] } },
  )
  return {
    car,
    reading,
    session: () => ongoing?.session.value,
    finished: () => ongoing?.finished.value,
  }
}

describe('useOngoingChargeSession', () => {
  beforeEach(() => {
    vi.mocked(vehicleApi.chargeSessions).mockReset()
  })

  it('takes the session that has not ended', async () => {
    const open = session('2026-12-17T12:00:00Z', null)
    vi.mocked(vehicleApi.chargeSessions).mockResolvedValue([
      open,
      session('2026-12-16T08:00:00Z', '2026-12-16T09:00:00Z'),
    ])
    const found = mountOngoing(VIN)
    await flushPromises()
    expect(found.session()).toEqual(open)
  })

  it('takes the newest session that has ended, for a charge that is done', async () => {
    const latest = session('2026-12-17T08:00:00Z', '2026-12-17T09:30:00Z')
    vi.mocked(vehicleApi.chargeSessions).mockResolvedValue([
      latest,
      session('2026-12-16T08:00:00Z', '2026-12-16T09:00:00Z'),
    ])
    const found = mountOngoing(VIN)
    await flushPromises()
    expect(found.finished()).toEqual(latest)
    expect(found.session()).toBeNull()
  })

  it('has none when every session has ended', async () => {
    vi.mocked(vehicleApi.chargeSessions).mockResolvedValue([
      session('2026-12-16T08:00:00Z', '2026-12-16T09:00:00Z'),
    ])
    const found = mountOngoing(VIN)
    await flushPromises()
    expect(found.session()).toBeNull()
  })

  it('asks again on a new reading', async () => {
    vi.mocked(vehicleApi.chargeSessions).mockResolvedValue([])
    const found = mountOngoing(VIN)
    await flushPromises()
    found.reading.value = 'second'
    await flushPromises()
    expect(vehicleApi.chargeSessions).toHaveBeenCalledTimes(2)
  })

  it('asks for nothing without a car', async () => {
    const found = mountOngoing(null)
    await flushPromises()
    expect(vehicleApi.chargeSessions).not.toHaveBeenCalled()
    expect(found.session()).toBeNull()
  })

  it('keeps what it had when the request fails', async () => {
    const open = session('2026-12-17T12:00:00Z', null)
    vi.mocked(vehicleApi.chargeSessions).mockResolvedValueOnce([open])
    const found = mountOngoing(VIN)
    await flushPromises()
    vi.mocked(vehicleApi.chargeSessions).mockRejectedValueOnce(new Error('offline'))
    found.reading.value = 'second'
    await flushPromises()
    expect(found.session()).toEqual(open)
  })
})
