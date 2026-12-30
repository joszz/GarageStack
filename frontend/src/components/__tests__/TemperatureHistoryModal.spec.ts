import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import type { DailyStat, TelemetrySnapshot, TemperaturePoint, Vehicle } from '@/services/vehicleApi'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { useVehicleStore } from '@/stores/vehicle'
import StatsChartCard from '../StatsChartCard.vue'
import TemperatureHistoryModal from '../TemperatureHistoryModal.vue'
import { DetailModalStub } from './stubs'

const api = vi.hoisted(() => ({
  dailyStats: vi.fn<(vin: string, from: string, to: string, tz: string) => Promise<DailyStat[]>>(),
  temperatures: vi.fn<(vin: string) => Promise<TemperaturePoint[]>>(),
}))
vi.mock('@/services/vehicleApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/services/vehicleApi')>()
  return { ...actual, vehicleApi: { ...actual.vehicleApi, ...api } }
})

const VIN = 'FAKEVN00000000001'
const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

function day(date: string, values: Partial<DailyStat> = {}): DailyStat {
  return {
    date,
    evSocPercent: null,
    fuelLevelPercent: null,
    tyrePressureFrontLeft: null,
    tyrePressureFrontRight: null,
    tyrePressureRearLeft: null,
    tyrePressureRearRight: null,
    batteryVoltageLow: null,
    counterTotal: null,
    sinceChargeTotal: null,
    counterUnbacked: false,
    distanceKm: null,
    ...values,
  }
}

const outside = (date: string, low: number, high: number, inside: number | null = null) =>
  day(date, {
    exteriorTemperatureLow: low,
    exteriorTemperatureHigh: high,
    interiorTemperatureHigh: inside,
  })

const CURVE: TemperaturePoint[] = [
  { at: '2026-12-28T10:00:00Z', interiorTemperature: 20, exteriorTemperature: 5 },
  { at: '2026-12-28T10:30:00Z', interiorTemperature: null, exteriorTemperature: null },
  { at: '2026-12-28T11:00:00Z', interiorTemperature: 14.2, exteriorTemperature: 4 },
]

async function render(curve: TemperaturePoint[], days: DailyStat[]) {
  api.temperatures.mockResolvedValue(curve)
  api.dailyStats.mockResolvedValue(days)
  const wrapper = mount(TemperatureHistoryModal, {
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

type Wrapper = Awaited<ReturnType<typeof render>>
const rows = (wrapper: Wrapper) =>
  wrapper
    .findAll('.detail-list__item')
    .map((row) =>
      ['label', 'value'].map((part) => row.get(`.detail-list__item-${part}`).text()).join(': '),
    )
const charts = (wrapper: Wrapper) =>
  wrapper.findAllComponents(StatsChartCard).map((chart) => chart.props())

function now(interiorTemperature: number | null, exteriorTemperature: number | null) {
  useVehicleStore().currentStatus = {
    interiorTemperature,
    exteriorTemperature,
  } as TelemetrySnapshot
}

describe('TemperatureHistoryModal', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    useVehicleStore().vehicles = [{ id: 1, vin: VIN } as Vehicle]
    api.dailyStats.mockReset()
    api.temperatures.mockReset()
  })

  it('charts the last two days inside and outside, a gap where the car slept', async () => {
    const [curve] = charts(await render(CURVE, []))

    expect(api.temperatures).toHaveBeenCalledWith(VIN)
    expect(curve!.title).toBe('Last 48 hours')
    expect(curve!.data.datasets.map((d) => [d.label, d.data])).toEqual([
      ['Inside (°C)', [20, null, 14.2]],
      ['Outside (°C)', [5, null, 4]],
    ])
  })

  it('charts how cold and warm each day got, with the level ice starts at once it got there', async () => {
    const [mild] = charts(await render([], [outside('2026-12-01', 4, 11)]))
    expect(mild!.data.datasets.map((d) => d.data)).toEqual([[11], [4]])

    const [cold] = charts(
      await render([], [outside('2026-12-01', 4, 11), outside('2026-12-02', -1, 3)]),
    )
    expect(cold!.data.datasets.map((d) => d.data)).toEqual([
      [11, 3],
      [4, -1],
      [2, 2],
    ])
    expect(cold!.data.datasets[2]!.label).toBe('Ice possible (2 °C)')
  })

  it('names the coldest and the warmest days, and counts the freezing ones', async () => {
    const wrapper = await render(CURVE, [
      outside('2026-12-01', 4, 11, 24),
      outside('2026-12-02', -1, 3, 21),
      outside('2026-12-03', 2, 9, null),
    ])

    expect(rows(wrapper)).toEqual([
      'Coldest outside, on 2 Dec: -1.0 °C',
      'Warmest outside, on 1 Dec: 11.0 °C',
      'Warmest inside, on 1 Dec: 24.0 °C',
      'Days with 2 °C or colder outside: 2 days',
    ])
  })

  it('says what it is now, and how far apart the two are', async () => {
    now(21, 14)
    expect(rows(await render([], []))).toEqual([
      'Inside: 21.0 °C',
      'Outside: 14.0 °C',
      'Warmer inside than outside: 7.0 °C',
    ])

    now(-3, 1)
    expect(rows(await render([], []))[2]).toBe('Colder inside than outside: 4.0 °C')

    now(10, null)
    expect(rows(await render([], []))).toEqual(['Inside: 10.0 °C'])
  })

  // A difference of 5 °C is 9 °F, not 41.
  it('follows the temperature unit, a difference included', async () => {
    useUiSettingsStore().units.temperature = 'fahrenheit'
    now(15, 10)
    const wrapper = await render(CURVE, [outside('2026-12-01', 0, 10)])

    expect(rows(wrapper).slice(0, 3)).toEqual([
      'Inside: 59.0 °F',
      'Outside: 50.0 °F',
      'Warmer inside than outside: 9.0 °F',
    ])
    expect(charts(wrapper)[0]!.data.datasets[1]!.data).toEqual([41, null, 39.2])
    expect(charts(wrapper)[1]!.data.datasets[1]!.data).toEqual([32])
  })

  it('says so when the car reported no temperatures', async () => {
    const wrapper = await render(
      [{ at: '2026-12-28T10:00:00Z', interiorTemperature: null, exteriorTemperature: null }],
      [day('2026-12-01')],
    )

    expect(charts(wrapper)).toEqual([])
    expect(wrapper.text()).toContain('No temperatures reported in the last 48 hours.')
    expect(wrapper.text()).toContain('No outside temperatures reported in the last 30 days.')
  })

  it('shows an error when the history cannot be read', async () => {
    api.temperatures.mockRejectedValue(new Error('offline'))
    api.dailyStats.mockResolvedValue([])
    const wrapper = mount(TemperatureHistoryModal, {
      props: { open: false },
      global: {
        plugins: [i18n],
        stubs: { DetailModal: DetailModalStub, StatsChartCard: true, FontAwesomeIcon: true },
      },
    })
    await wrapper.setProps({ open: true })
    await flushPromises()

    expect(wrapper.find('[role="alert"]').exists()).toBe(true)
  })
})
