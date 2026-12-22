import { describe, it, expect, beforeEach } from 'vitest'
import { defineComponent, h, ref } from 'vue'
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import nl from '@/locales/nl.json'
import type { DailyStat } from '@/services/vehicleApi'
import type { VehicleType } from '@/stores/vehicle'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { bucketDays, type StatsBucket } from '@/utils/statistics'
import { counterScale, energyUnit, type CounterScale } from '@/utils/energy'
import {
  useLevelChart,
  useStatisticsCharts,
  type LevelKind,
} from '@/composables/useStatisticsCharts'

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

function bucket(key: string, days: DailyStat[]): StatsBucket {
  return { key, start: new Date(`${key}T00:00:00`), days }
}

function chartsFor(
  type: VehicleType,
  buckets: StatsBucket[] = [],
  locale: 'en' | 'nl' = 'en',
  // Counters already on the car's real pack, unless a test says otherwise.
  scale: CounterScale = { unit: energyUnit(type), factor: 1 },
  auxBatteryWarning: number | null = null,
) {
  const i18n = createI18n({ legacy: false, locale, messages: { en, nl } })
  const result: { charts: ReturnType<typeof useStatisticsCharts> | null } = { charts: null }
  mount(
    defineComponent({
      setup() {
        result.charts = useStatisticsCharts(
          ref(buckets),
          ref('day'),
          ref(type),
          ref(scale),
          ref(auxBatteryWarning),
        )
        return () => h('div')
      },
    }),
    { global: { plugins: [i18n] } },
  )
  return result.charts!.value
}

function chart(
  type: VehicleType,
  id: string,
  buckets: StatsBucket[] = [],
  locale: 'en' | 'nl' = 'en',
) {
  return chartsFor(type, buckets, locale).find((c) => c.id === id)!
}

const TWO_DAYS = [
  bucket('2026-10-14', [
    day('2026-10-14', { evSocPercent: 60, tyrePressureFrontLeft: 2.4, counterTotal: 5 }),
  ]),
  bucket('2026-10-15', [
    day('2026-10-15', { evSocPercent: 40, tyrePressureFrontLeft: 2.2, counterTotal: 7 }),
  ]),
]

describe('useStatisticsCharts', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    useUiSettingsStore().units = { ...useUiSettingsStore().units, pressure: 'bar' }
  })

  describe('daily energy chart', () => {
    it('is offered to a BEV, in kWh', () => {
      const c = chart('bev', 'dailyKwhChart')

      expect(c.vehicleApplicable).toBe(true)
      expect(c.title).toBe(en.statistics.energyChart.day)
    })

    it('is offered to a plug-in hybrid, in kWh', () => {
      const c = chart('phev', 'dailyKwhChart')

      expect(c.vehicleApplicable).toBe(true)
      expect(c.title).toBe(en.statistics.energyChart.day)
    })

    it('is offered to a plain hybrid, as fuel', () => {
      const c = chart('hev', 'dailyKwhChart')

      expect(c.vehicleApplicable).toBe(true)
      expect(c.icon).toBe('gas-pump')
    })

    it('waits for the drivetrain to be known', () => {
      expect(chart('unknown', 'dailyKwhChart').vehicleApplicable).toBe(false)
    })

    it('adds up each point', () => {
      expect(chart('bev', 'dailyKwhChart', TWO_DAYS).data.datasets[0]!.data).toEqual([5, 7])
    })

    // Issue #570: a plug-in hybrid's counters come on MG's nominal 72.5 kWh pack.
    it("rescales a plug-in hybrid's points to its configured pack", () => {
      const scale = counterScale('phev', 29, 72.5)
      const c = chartsFor('phev', TWO_DAYS, 'en', scale).find((d) => d.id === 'dailyKwhChart')!

      expect(c.applicable).toBe(true)
      expect(c.data.datasets[0]!.data).toEqual([2, 2.8])
    })

    it("leaves out a plug-in hybrid's chart until its pack size is configured", () => {
      const scale = counterScale('phev', null, 72.5)
      const c = chartsFor('phev', TWO_DAYS, 'en', scale).find((d) => d.id === 'dailyKwhChart')!

      expect(c.vehicleApplicable).toBe(true)
      expect(c.applicable).toBe(false)
    })

    it('draws no efficiency line without a distance to divide by', () => {
      const c = chart('bev', 'dailyKwhChart', TWO_DAYS)

      expect(c.data.datasets).toHaveLength(1)
      expect(c.options.scales).not.toHaveProperty('y1')
    })

    it('draws the efficiency per point on its own axis, skipping a point with little driving', () => {
      const c = chart('bev', 'dailyKwhChart', [
        bucket('2026-10-14', [day('2026-10-14', { counterTotal: 5, distanceKm: 40 })]),
        bucket('2026-10-15', [day('2026-10-15', { counterTotal: 0.4, distanceKm: 2 })]),
      ])
      const line = c.data.datasets[1]!

      expect(line.label).toBe('kWh/100 km')
      expect(line.data).toEqual([12.5, null])
      expect(line).toMatchObject({ type: 'line', yAxisID: 'y1' })
      expect(c.options.scales).toHaveProperty('y1')
    })

    it('draws fuel consumption on a hybrid', () => {
      const c = chart('hev', 'dailyKwhChart', [
        bucket('2026-10-14', [day('2026-10-14', { counterTotal: 394, distanceKm: 59 })]),
      ])

      expect(c.data.datasets[1]!.label).toBe('L/100 km')
      expect(c.data.datasets[1]!.data).toEqual([6.68])
    })
  })

  describe('temperature chart', () => {
    // Three cold days and a mild one: 7.0 L/100 km below freezing, 5.0 at 12 degrees.
    const WINTER_AND_SPRING = [
      bucket('2026-01-14', [
        day('2026-01-14', { counterTotal: 210, distanceKm: 30, exteriorTemperature: -2.5 }),
        day('2026-01-15', { counterTotal: 140, distanceKm: 20, exteriorTemperature: -0.4 }),
        day('2026-01-16', { counterTotal: 5, distanceKm: 1, exteriorTemperature: 3 }),
      ]),
      bucket('2026-04-14', [
        day('2026-04-14', { counterTotal: 250, distanceKm: 50, exteriorTemperature: 12.1 }),
        day('2026-04-15', { counterTotal: 90, distanceKm: 30 }),
      ]),
    ]

    it("draws a hybrid's consumption per band of outside temperature, coldest first", () => {
      const c = chart('hev', 'temperatureChart', WINTER_AND_SPRING)

      expect(c.applicable).toBe(true)
      expect(c.title).toBe(en.statistics.temperatureChart.fuel)
      expect(c.data.labels).toEqual(['-5 to 0 °C', '10 to 15 °C'])
      expect(c.data.datasets[0]!.label).toBe('L/100 km')
      expect(c.data.datasets[0]!.data).toEqual([7, 5])
    })

    it('names the bands in the chosen temperature unit', () => {
      useUiSettingsStore().units = { ...useUiSettingsStore().units, temperature: 'fahrenheit' }

      expect(chart('hev', 'temperatureChart', WINTER_AND_SPRING).data.labels).toEqual([
        '23 to 32 °F',
        '50 to 59 °F',
      ])
    })

    it('reads as efficiency on a car that counts energy', () => {
      expect(chart('bev', 'temperatureChart').title).toBe(en.statistics.temperatureChart.energy)
    })

    it('has nothing to draw without a day that reports its temperature', () => {
      expect(chart('hev', 'temperatureChart', TWO_DAYS).applicable).toBe(false)
    })
  })

  it('offers each drivetrain only the charts that mean something for it', () => {
    const offered = (type: VehicleType) =>
      chartsFor(type)
        .filter((c) => c.vehicleApplicable)
        .map((c) => c.id)

    expect(offered('bev')).toEqual([
      'evChart',
      'tyreChart',
      'dailyKwhChart',
      'temperatureChart',
      'battery12vChart',
    ])
    expect(offered('phev')).toEqual([
      'evChart',
      'tyreChart',
      'hybridSocChart',
      'dailyKwhChart',
      'temperatureChart',
      'battery12vChart',
    ])
    expect(offered('hev')).toEqual([
      'tyreChart',
      'hybridSocChart',
      'dailyKwhChart',
      'temperatureChart',
      'battery12vChart',
    ])
  })

  // Where the 12 V battery rested each point, against the level it is warned below.
  it("draws the 12 V battery's daily lowest against the warning level", () => {
    const buckets = bucketDays(
      [
        day('2026-11-24', { batteryVoltageLow: 12.2 }),
        day('2026-11-25', { batteryVoltageLow: 11.7 }),
        day('2026-11-26'),
      ],
      'day',
    )
    const chart = chartsFor('bev', buckets, 'en', undefined, 12).find(
      (c) => c.id === 'battery12vChart',
    )!
    const [lows, warning] = chart.data.datasets

    expect(chart.applicable).toBe(true)
    expect(lows!.data).toEqual([12.2, 11.7, null])
    expect(warning!.data).toEqual([12, 12, 12])
    expect((warning as { borderDash?: number[] }).borderDash).toEqual([6, 4])
    // Half volts a fifth of a volt clear of what is drawn (from 11.5 V), and at least a volt and a
    // half tall, so to 13 V rather than 12.5 V.
    const y = (chart.options.scales as Record<string, { min: number; max: number }>).y!
    expect([y.min, y.max]).toEqual([11.5, 13])
  })

  it('leaves the warning line out while the low-12V warning is off, and the chart without lows', () => {
    const buckets = bucketDays([day('2026-11-24', { batteryVoltageLow: 12.4 })], 'day')
    const chart = chartsFor('bev', buckets).find((c) => c.id === 'battery12vChart')!
    expect(chart.data.datasets).toHaveLength(1)

    const empty = chartsFor('bev', bucketDays([day('2026-11-24')], 'day')).find(
      (c) => c.id === 'battery12vChart',
    )!
    expect(empty.applicable).toBe(false)
  })

  // A canvas draws in whatever colours it is given; left alone, Chart.js greys suit neither theme.
  it("draws axes, grid and legend in the theme's chart colours", () => {
    document.documentElement.style.setProperty('--chart-text', '#5a6a7e')
    document.documentElement.style.setProperty('--chart-grid', '#cdd5df')
    const options = chart('bev', 'tyreChart', TWO_DAYS).options as {
      plugins: { legend: { labels: { color: string } } }
      scales: Record<'x' | 'y', { ticks: { color: string }; grid: { color: string } }>
    }
    document.documentElement.style.removeProperty('--chart-text')
    document.documentElement.style.removeProperty('--chart-grid')

    expect(options.plugins.legend.labels.color).toBe('#5a6a7e')
    expect(options.scales.x.ticks.color).toBe('#5a6a7e')
    expect(options.scales.y.ticks.color).toBe('#5a6a7e')
    expect(options.scales.x.grid.color).toBe('#cdd5df')
    expect(options.scales.y.grid.color).toBe('#cdd5df')
  })

  // On a phone's narrow chart the dates would otherwise run together ("22 Nov26 Nov").
  it('keeps room between the dates along the bottom, skipping one that does not fit', () => {
    const x = (
      chart('bev', 'evChart', TWO_DAYS).options as {
        scales: { x: { ticks: { autoSkip: boolean; autoSkipPadding: number } } }
      }
    ).scales.x.ticks

    expect(x.autoSkip).toBe(true)
    expect(x.autoSkipPadding).toBeGreaterThanOrEqual(12)
  })

  it('has nothing to draw until there is data', () => {
    expect(chart('bev', 'evChart').applicable).toBe(false)
    expect(chart('bev', 'evChart', TWO_DAYS).applicable).toBe(true)
  })

  it('draws the battery level per point', () => {
    expect(chart('bev', 'evChart', TWO_DAYS).data.datasets[0]!.data).toEqual([60, 40])
  })

  it('names the tyres in the interface language', () => {
    const labels = (locale: 'en' | 'nl') =>
      chart('bev', 'tyreChart', TWO_DAYS, locale).data.datasets.map((d) => d.label)

    expect(labels('en')).toEqual(['FL (bar)', 'FR (bar)', 'RL (bar)', 'RR (bar)'])
    expect(labels('nl')).toEqual(['LV (bar)', 'RV (bar)', 'LA (bar)', 'RA (bar)'])
  })

  it('shows tyre pressure in the chosen unit', () => {
    useUiSettingsStore().units = { ...useUiSettingsStore().units, pressure: 'psi' }

    const frontLeft = chart('bev', 'tyreChart', TWO_DAYS).data.datasets[0]!

    expect(frontLeft.label).toBe('FL (psi)')
    expect((frontLeft.data as number[]).map((v) => Math.round(v))).toEqual([35, 32])
  })
})

describe('useLevelChart', () => {
  function levelChart(level: LevelKind, buckets: StatsBucket[]) {
    const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
    const result: { chart: ReturnType<typeof useLevelChart> | null } = { chart: null }
    mount(
      defineComponent({
        setup() {
          result.chart = useLevelChart(ref(buckets), ref('day'), ref(level))
          return () => h('div')
        },
      }),
      { global: { plugins: [i18n] } },
    )
    return result.chart!.value
  }

  beforeEach(() => setActivePinia(createPinia()))

  it('draws the tank on its own, per point', () => {
    const c = levelChart('fuel', [
      bucket('2026-10-14', [day('2026-10-14', { fuelLevelPercent: 70, evSocPercent: 50 })]),
      bucket('2026-10-15', [day('2026-10-15', { fuelLevelPercent: 64, evSocPercent: 55 })]),
    ])

    expect(c.title).toBe(en.vehicle.fuel)
    expect(c.data.datasets).toHaveLength(1)
    expect(c.data.datasets[0]!.data).toEqual([70, 64])
    expect(c.hasReadings).toBe(true)
  })

  it('has nothing to draw when the car reported none of the level', () => {
    expect(levelChart('fuel', TWO_DAYS).hasReadings).toBe(false)
    expect(levelChart('battery', TWO_DAYS).hasReadings).toBe(true)
  })
})
