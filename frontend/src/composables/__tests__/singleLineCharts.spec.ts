import { describe, it, expect, beforeEach } from 'vitest'
import { defineComponent, h, ref, type ComputedRef } from 'vue'
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import type { ChargeSessionPowerPoint, TripPoint } from '@/services/vehicleApi'
import type { TripLogEntry } from '@/services/tripLogApi'
import { logEntry } from '@/services/__tests__/tripLogFixtures'
import type { LineChart } from '@/utils/lineChart'
import { useChargePowerChart } from '../useChargePowerChart'
import { useRouteRunsChart } from '../useRouteRunsChart'
import { useTripSpeedChart } from '../useTripSpeedChart'

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

function inComponent<T>(make: () => T): T {
  let made!: T
  mount(
    defineComponent({
      setup() {
        made = make()
        return () => h('div')
      },
    }),
    { global: { plugins: [i18n] } },
  )
  return made
}

const point = (minute: number, speed: number | null): TripPoint => ({
  recordedAt: `2026-09-24T12:${String(minute).padStart(2, '0')}:00.000Z`,
  latitude: 52,
  longitude: 5,
  speed,
})

const yAxis = (chart: ComputedRef<LineChart | null>) => chart.value!.options.scales!.y

describe('the single-line charts', () => {
  beforeEach(() => {
    localStorage.clear()
    setActivePinia(createPinia())
  })

  it('draws a trip speed from zero, and none when no fix carried one', () => {
    const points = ref<TripPoint[] | null>([point(1, null), point(2, null)])
    const chart = inComponent(() => useTripSpeedChart(points))
    expect(chart.value).toBeNull()

    points.value = [point(1, 30), point(2, null), point(3, 50)]
    expect(chart.value!.data.datasets[0]).toMatchObject({
      label: 'Speed (km/h)',
      data: [30, null, 50],
      fill: true,
      spanGaps: true,
    })
    expect(yAxis(chart)).toMatchObject({ min: 0 })
  })

  it('draws a charge in kW from zero, and none before the curve has loaded', () => {
    const points = ref<ChargeSessionPowerPoint[] | null>(null)
    const chart = inComponent(() => useChargePowerChart(points))
    expect(chart.value).toBeNull()

    points.value = [
      { recordedAt: '2026-09-24T22:00:00.000Z', powerKw: 7.2 },
      { recordedAt: '2026-09-24T22:10:00.000Z', powerKw: 7.4 },
    ]
    expect(chart.value!.data.datasets[0]!.data).toEqual([7.2, 7.4])
    expect(yAxis(chart)).toMatchObject({ min: 0, title: { display: true, text: 'kW' } })
  })

  it('draws a route run as a dot from zero, and nothing for a single run', () => {
    const runs = ref<TripLogEntry[]>([logEntry()])
    const charts = inComponent(() =>
      useRouteRunsChart(runs, ref({ unit: 'kwh' as const, factor: 0.1 })),
    )
    expect(charts.duration.value).toBeNull()

    runs.value = [logEntry({ id: 1 }), logEntry({ id: 2, endedAt: '2026-09-24T13:16:00.000Z' })]
    expect(charts.duration.value!.data.datasets[0]).toMatchObject({
      data: [34, 44],
      pointRadius: 3,
      pointHoverRadius: 5,
    })
    expect(yAxis(charts.duration)).toMatchObject({ beginAtZero: true })
  })
})
