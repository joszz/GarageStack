import { describe, it, expect, vi, beforeEach } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import type { DailyStat, Vehicle, VehicleSettings } from '@/services/vehicleApi'
import { useVehicleStore } from '@/stores/vehicle'
import Battery12vHistoryModal from '../Battery12vHistoryModal.vue'
import { DetailModalStub } from './stubs'

const api = vi.hoisted(() => ({
  dailyStats: vi.fn<(vin: string, from: string, to: string, tz: string) => Promise<DailyStat[]>>(),
  settings: vi.fn<(vin: string) => Promise<VehicleSettings>>(),
}))
vi.mock('@/services/vehicleApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/services/vehicleApi')>()
  return {
    ...actual,
    vehicleApi: { ...actual.vehicleApi, dailyStats: api.dailyStats, settings: api.settings },
  }
})

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

function day(date: string, low: number | null): DailyStat {
  return {
    date,
    evSocPercent: null,
    fuelLevelPercent: null,
    tyrePressureFrontLeft: null,
    tyrePressureFrontRight: null,
    tyrePressureRearLeft: null,
    tyrePressureRearRight: null,
    batteryVoltageLow: low,
    counterTotal: null,
    sinceChargeTotal: null,
    counterUnbacked: false,
    distanceKm: null,
  }
}

function settings(warning: number | null): VehicleSettings {
  return {
    values: { auxBatteryLowVolt: warning },
    defaults: { auxBatteryLowVolt: 12 },
  } as unknown as VehicleSettings
}

async function render(days: DailyStat[]) {
  api.dailyStats.mockResolvedValue(days)
  const wrapper = mount(Battery12vHistoryModal, {
    props: { open: false },
    global: {
      plugins: [i18n],
      stubs: { DetailModal: DetailModalStub, StatsChartCard: true, FontAwesomeIcon: true },
    },
  })
  await wrapper.setProps({ open: true })
  await flushPromises()
  return wrapper
}

const rows = (wrapper: Awaited<ReturnType<typeof render>>) =>
  wrapper.findAll('.detail-list__item').map((row) => ({
    text: row.text(),
    alert: row.classes().includes('detail-list__item--alert'),
  }))

describe('Battery12vHistoryModal', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    useVehicleStore().vehicles = [{ id: 1, vin: 'FAKEVN00000000001' } as Vehicle]
    api.dailyStats.mockReset()
    api.settings.mockReset().mockResolvedValue(settings(null))
  })

  it("asks for the last month's days and the car's warning level when opened", async () => {
    await render([])

    const [vin, from, to] = api.dailyStats.mock.calls[0]!
    expect(vin).toBe('FAKEVN00000000001')
    const span =
      (new Date(`${to}T00:00:00`).getTime() - new Date(`${from}T00:00:00`).getTime()) / 864e5
    expect(Math.round(span)).toBe(29)
    expect(api.settings).toHaveBeenCalledWith('FAKEVN00000000001')
  })

  it('says how low it rested, how often below the warning level, and where it is heading', async () => {
    const days = [
      ...Array.from({ length: 7 }, (_, i) => day(`2026-11-0${i + 1}`, 12.4)),
      day('2026-11-20', 12.1),
      day('2026-11-25', 11.7),
      ...Array.from({ length: 5 }, (_, i) => day(`2026-11-2${i + 6}`, 11.9)),
    ]
    const wrapper = await render(days)
    const [lowest, below, trend] = rows(wrapper)

    expect(wrapper.find('stats-chart-card-stub').exists()).toBe(true)
    expect(lowest!.text).toContain('11.7 V')
    expect(lowest!.text).toContain('25 Nov')
    expect(lowest!.alert).toBe(true)
    // 25 Nov and the five days of 11.9 V after it: six below 12 V.
    expect(below!.text).toContain('Days below 12.0 V')
    expect(below!.text).toContain('6 days')
    expect(trend!.text).toContain(en.battery12vHistory.trend.dropping)
    expect(trend!.alert).toBe(true)
  })

  it('calls a battery holding within a tenth of a volt steady', async () => {
    const days = Array.from({ length: 14 }, (_, i) =>
      day(`2026-11-${String(i + 1).padStart(2, '0')}`, i === 3 ? 12.3 : 12.5),
    )
    const [, below, trend] = rows(await render(days))

    expect(below!.text).toContain('0 days')
    expect(below!.alert).toBe(false)
    expect(trend!.text).toContain(en.battery12vHistory.trend.steady)
    expect(trend!.alert).toBe(false)
  })

  it('leaves the warning level out while that warning is switched off', async () => {
    api.settings.mockResolvedValue(settings(0))
    const texts = rows(await render([day('2026-11-01', 11.6), day('2026-11-02', 11.6)])).map(
      (r) => r.text,
    )

    expect(texts.some((t) => t.includes('Days below'))).toBe(false)
  })

  it('says so when the car reported nothing parked in the month', async () => {
    const wrapper = await render([day('2026-11-01', null)])

    expect(wrapper.find('stats-chart-card-stub').exists()).toBe(false)
    expect(wrapper.text()).toContain(en.battery12vHistory.noData)
  })
})
