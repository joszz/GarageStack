import { computed, type Ref } from 'vue'
import { useI18n } from 'vue-i18n'
import type { ChartData, ChartOptions } from 'chart.js'
import type { StatsChartType } from '@/components/StatsChartCard.vue'
import type { DailyStat } from '@/services/vehicleApi'
import type { StatsChartId } from '@/stores/settingsShared'
import type { VehicleType } from '@/stores/vehicle'
import {
  counterOverDistance,
  dailyCounterTotal,
  efficiency,
  energyUnit,
  litres,
  MIN_EFFICIENCY_DISTANCE_KM,
  type CounterScale,
} from '@/utils/energy'
import { formatDate, formatNumber, numberLocale } from '@/utils/format'
import {
  bucketAverages,
  bucketHighest,
  bucketLowest,
  bucketTickFormat,
  bucketTotals,
  roundedRange,
  roundTo2,
  TEMPERATURE_BAND_C,
  temperatureBands,
  type StatsBucket,
} from '@/utils/statistics'
import type { StatsGrouping } from '@/utils/statsPeriod'
import { FREEZING_C } from '@/utils/temperature'
import { burnsFuel, mayPlugIn, plugsIn } from '@/utils/vehicleType'
import { useChartTheme, type ChartColor } from './useChartTheme'
import { useUnits } from './useUnits'

export interface ChartDef {
  id: StatsChartId
  icon: string
  title: string
  description: string
  /** Whether this chart means anything for the drivetrain at all. */
  vehicleApplicable: boolean
  /** Whether there is something to draw right now. */
  applicable: boolean
  type: StatsChartType
  data: ChartData<StatsChartType>
  options: ChartOptions<StatsChartType>
}

const CHART_ICONS: Record<StatsChartId, string> = {
  evChart: 'bolt',
  tyreChart: 'gauge',
  hybridSocChart: 'wave-square',
  dailyKwhChart: 'bolt-lightning',
  temperatureChart: 'temperature-half',
  battery12vChart: 'battery-three-quarters',
}

const WARNING_COLOR = '--series-4'
const WARM_COLOR = '--series-3'
const COLD_COLOR = '--series-1'
const TEMPERATURE_BAND_FILL = 'rgba(148,163,184,0.18)'

// The 12 V axis spans at least this many volts, so a calm week does not look like a storm.
const MIN_VOLT_SPAN = 1.5

// Named in the legend by their short translated position (FL in English, LV in Dutch, DI in Spanish, DE in Portuguese).
const TYRE_SERIES: {
  position: 'frontLeft' | 'frontRight' | 'rearLeft' | 'rearRight'
  read: (d: DailyStat) => number | null
  color: ChartColor
}[] = [
  { position: 'frontLeft', read: (p) => p.tyrePressureFrontLeft, color: '--series-3' },
  { position: 'frontRight', read: (p) => p.tyrePressureFrontRight, color: '--series-4' },
  { position: 'rearLeft', read: (p) => p.tyrePressureRearLeft, color: '--series-5' },
  { position: 'rearRight', read: (p) => p.tyrePressureRearRight, color: '--series-6' },
]

/** A level the car reports in percent: the fuel tank's, or the traction battery's charge. */
export type LevelKind = 'fuel' | 'battery'

// Each level's line, in the colour every chart draws it in, filled where it is the only line.
const LEVEL_SERIES: Record<
  LevelKind,
  {
    labelKey: string
    icon: string
    read: (d: DailyStat) => number | null
    color: ChartColor
  }
> = {
  battery: {
    labelKey: 'vehicle.evSoc',
    icon: 'bolt',
    read: (d) => d.evSocPercent,
    color: '--series-2',
  },
  fuel: {
    labelKey: 'vehicle.fuel',
    icon: 'gas-pump',
    read: (d) => d.fuelLevelPercent,
    color: '--series-1',
  },
}

// A level's axis runs the whole way, so a quarter tank looks like one.
const PERCENT_AXIS = { min: 0, max: 100 }

// Every line series shares the same shape and styling; only label, data and colour differ.
function lineDataset(label: string, data: (number | null)[], color: string, fillColor?: string) {
  return {
    label,
    data,
    borderColor: color,
    backgroundColor: fillColor ?? 'transparent',
    fill: fillColor !== undefined,
    tension: 0.3,
    spanGaps: true,
    pointRadius: 2,
    pointHoverRadius: 4,
  }
}

// A level to stay clear of, straight across a chart of `points` points, dashed and without dots.
function thresholdDataset(label: string, value: number, points: number, color: string) {
  return {
    ...lineDataset(label, Array<number>(points).fill(value), color),
    borderDash: [6, 4],
    borderWidth: 1.5,
    pointRadius: 0,
    pointHoverRadius: 0,
    tension: 0,
  }
}

/**
 * What every chart of a period's points shares: each point's name, in full for the tooltip and
 * briefly for the axis, the axes, legend and theme colours, and the line a level draws.
 */
function useChartFrame(buckets: Ref<StatsBucket[]>, grouping: Ref<StatsGrouping>) {
  const { t } = useI18n()
  const chartTheme = useChartTheme()

  // The tooltip names a point in full: the day, the week it starts, or the month.
  const labels = computed(() =>
    buckets.value.map((b) => {
      if (grouping.value === 'month') return formatDate(b.start, { month: 'long', year: 'numeric' })
      const day = formatDate(b.start)
      return grouping.value === 'week' ? t('statistics.weekOf', { date: day }) : day
    }),
  )
  // The axis names each point briefly, since a month of full dates crowds a phone's chart.
  const tickLabels = computed(() => {
    const options = bucketTickFormat(buckets.value, grouping.value)
    return buckets.value.map((b) => formatDate(b.start, options))
  })

  // All charts share the same responsive/axis setup; they differ only in aspect ratio, legend
  // and y-axis range. The locale makes axis and tooltip numbers read like the rest of the page,
  // and the theme's colours make the axes, grid and legend fit it. A second series in another
  // unit gets its own axis on the right, without gridlines of its own.
  function chartOptions(
    aspectRatio: number,
    legend: boolean,
    y: { min: number; max?: number },
    y1?: { min: number },
    xLabels?: Ref<string[]>,
  ) {
    const { text, grid } = chartTheme.value
    const axis = { grid: { color: grid }, border: { color: grid } }
    const rightAxis = y1 && {
      y1: {
        ...y1,
        position: 'right' as const,
        grid: { drawOnChartArea: false },
        border: { color: grid },
        ticks: { color: text },
      },
    }
    return {
      locale: numberLocale(),
      responsive: true,
      maintainAspectRatio: true,
      aspectRatio,
      animation: false as const,
      plugins: { legend: { display: legend, labels: { color: text } } },
      scales: {
        x: {
          ...axis,
          ticks: {
            color: text,
            maxRotation: 0,
            autoSkip: true,
            maxTicksLimit: 8,
            // Room between two dates, which a phone's narrow chart would otherwise run together:
            // a date that does not fit with it is skipped.
            autoSkipPadding: 16,
            // On a category axis a tick's value is the index of its label.
            callback: (value: string | number) =>
              (xLabels ?? tickLabels).value[Number(value)] ?? value,
          },
        },
        y: { ...y, ...axis, ticks: { color: text } },
        ...rightAxis,
      },
    }
  }

  function levelDataset(level: LevelKind, filled: boolean) {
    const series = LEVEL_SERIES[level]
    return lineDataset(
      `${t(series.labelKey)} (%)`,
      bucketAverages(buckets.value, series.read),
      chartTheme.value.color(series.color),
      filled ? chartTheme.value.color(series.color, 0.1) : undefined,
    )
  }

  return { labels, chartOptions, levelDataset, chartTheme }
}

/**
 * The statistics view's charts, one point per day, week or month of the period: the traction
 * battery, the tyres, a hybrid's battery against its tank, the energy (or fuel) used and the 12 V
 * battery. Levels average over a point's days; energy adds up; the 12 V battery takes a point's
 * lowest day. Each carries whether it applies to this drivetrain and whether there is anything to
 * draw yet. `auxBatteryWarning` is the 12 V warning level drawn across its chart, if any.
 */
export function useStatisticsCharts(
  buckets: Ref<StatsBucket[]>,
  grouping: Ref<StatsGrouping>,
  vehicleType: Ref<VehicleType>,
  counterScale: Ref<CounterScale>,
  auxBatteryWarning: Ref<number | null> = computed(() => null),
): Ref<ChartDef[]> {
  const { t } = useI18n()
  const units = useUnits()
  const { labels, chartOptions, levelDataset, chartTheme } = useChartFrame(buckets, grouping)

  const hasLargeEv = computed(() => mayPlugIn(vehicleType.value))
  const isHybrid = computed(() => burnsFuel(vehicleType.value))
  // Every known drivetrain counts its daily energy: a plain hybrid in litres of fuel, a plug-in
  // in kWh. Only an undetected car is left out, since its counter could be either.
  const countsDailyEnergy = computed(
    () => burnsFuel(vehicleType.value) || plugsIn(vehicleType.value),
  )
  const hasData = computed(() => buckets.value.length > 0)

  const evChartData = computed(() => ({
    labels: labels.value,
    datasets: [levelDataset('battery', true)],
  }))

  const tyreChartData = computed(() => {
    const u = units.value
    return {
      labels: labels.value,
      datasets: TYRE_SERIES.map(({ position, read, color }) =>
        lineDataset(
          `${t(`vehicle.diagram.tyrePositionShort.${position}`)} (${u.symbol('pressure')})`,
          bucketAverages(buckets.value, read).map((bar) =>
            bar === null ? null : u.convert('pressure', bar),
          ),
          chartTheme.value.color(color),
        ),
      ),
    }
  })

  const hybridSocChartData = computed(() => ({
    labels: labels.value,
    datasets: [levelDataset('battery', false), levelDataset('fuel', false)],
  }))

  // The same counter, read in the unit this drivetrain actually reports: kWh out of the traction
  // battery on a plug-in car, litres of fuel on a plain hybrid. See utils/energy.
  const reportsFuelCounter = computed(() => energyUnit(vehicleType.value) === 'litres')

  // How much each point used per distance, from the same days as its bar: kWh/100 km on a
  // plug-in car, fuel consumption on a hybrid. A point with too little driving has none.
  const efficiencyQuantity = computed(() =>
    reportsFuelCounter.value ? ('fuelConsumption' as const) : ('energyPerDistance' as const),
  )
  const efficiencyPoints = computed(() =>
    buckets.value.map((bucket) => {
      const used = efficiency(
        counterOverDistance(bucket.days, counterScale.value),
        energyUnit(vehicleType.value),
      )
      return used ? roundTo2(units.value.convert(used.quantity, used.metric)) : null
    }),
  )
  const hasEfficiency = computed(() => efficiencyPoints.value.some((p) => p !== null))

  const dailyEnergyChartData = computed(() => ({
    labels: labels.value,
    datasets: [
      {
        type: 'bar' as const,
        order: 1,
        label: reportsFuelCounter.value ? units.value.symbol('volume') : t('common.kwh'),
        data: bucketTotals(buckets.value, (d) => dailyCounterTotal(d, counterScale.value)).map(
          (total) => {
            const fuel = reportsFuelCounter.value ? litres(total) : null
            const used = fuel !== null ? units.value.convert('volume', fuel) : total
            return used !== null ? roundTo2(used) : null
          },
        ),
        borderColor: chartTheme.value.color('--series-3'),
        backgroundColor: chartTheme.value.color('--series-3', 0.7),
      },
      // Drawn over the bars, on the right-hand axis, and only where there is something to draw.
      ...(hasEfficiency.value
        ? [
            {
              ...lineDataset(
                units.value.symbol(efficiencyQuantity.value),
                efficiencyPoints.value,
                chartTheme.value.color('--series-2'),
              ),
              type: 'line' as const,
              order: 0,
              yAxisID: 'y1',
            },
          ]
        : []),
    ],
  }))

  // Every day of the period in temperature bands, coldest first, each with what its days used
  // per distance. A band with too little driving to say anything is left off the chart.
  const bands = computed(() =>
    temperatureBands(
      buckets.value.flatMap((b) => b.days),
      counterScale.value,
    ).flatMap((band) => {
      const used = efficiency(band.used, energyUnit(vehicleType.value))
      return used
        ? [{ ...band, value: roundTo2(units.value.convert(used.quantity, used.metric)) }]
        : []
    }),
  )
  const bandLabels = computed(() => {
    const u = units.value
    const degrees = (c: number) => Math.round(u.convert('temperature', c))
    return bands.value.map((band) =>
      t('statistics.temperatureBand', {
        from: degrees(band.fromC),
        to: degrees(band.fromC + TEMPERATURE_BAND_C),
        unit: u.symbol('temperature'),
      }),
    )
  })
  const temperatureChartData = computed(() => ({
    labels: bandLabels.value,
    datasets: [
      {
        label: units.value.symbol(efficiencyQuantity.value),
        data: bands.value.map((band) => band.value),
        borderColor: chartTheme.value.color('--chart-bar'),
        backgroundColor: chartTheme.value.color('--chart-bar', 0.7),
      },
    ],
  }))
  const temperatureOptions = computed(() =>
    chartOptions(2.6, false, { min: 0 }, undefined, bandLabels),
  )

  // Where the 12 V battery rested each point: its lowest parked reading, a point's lowest day.
  const batteryLows = computed(() =>
    bucketLowest(buckets.value, (d) => d.batteryVoltageLow).map((v) =>
      v === null ? null : roundTo2(v),
    ),
  )
  const hasBatteryLows = computed(() => batteryLows.value.some((v) => v !== null))
  const battery12vChartData = computed(() => {
    const warning = auxBatteryWarning.value
    return {
      labels: labels.value,
      datasets: [
        lineDataset(
          t('statistics.battery12vChart.lowest'),
          batteryLows.value,
          chartTheme.value.color('--chart-12v'),
        ),
        // The level the low-12V notification warns below, straight across, without points.
        ...(warning !== null
          ? [
              thresholdDataset(
                t('statistics.battery12vChart.warning', { volts: formatNumber(warning) }),
                warning,
                labels.value.length,
                chartTheme.value.color(WARNING_COLOR),
              ),
            ]
          : []),
      ],
    }
  })
  const voltOptions = computed(() => {
    const warning = auxBatteryWarning.value
    const values = [
      ...batteryLows.value.filter((v): v is number => v !== null),
      ...(warning !== null ? [warning] : []),
    ]
    // Half volts around what is drawn, a fifth of a volt clear of it.
    const min = values.length ? Math.floor((Math.min(...values) - 0.2) * 2) / 2 : 11.5
    const max = values.length ? Math.ceil((Math.max(...values) + 0.2) * 2) / 2 : 13
    return chartOptions(2.6, warning !== null, { min, max: Math.max(max, min + MIN_VOLT_SPAN) })
  })

  const percentOptions = computed(() => chartOptions(2.6, false, PERCENT_AXIS))
  const pressureOptions = computed(() => {
    const u = units.value
    return chartOptions(
      2.3,
      true,
      roundedRange(u.convert('pressure', 1.5), u.convert('pressure', 3.5)),
    )
  })
  const hybridSocOptions = computed(() => chartOptions(2.6, true, PERCENT_AXIS))
  const kwhOptions = computed(() =>
    hasEfficiency.value
      ? chartOptions(2.6, true, { min: 0 }, { min: 0 })
      : chartOptions(2.6, false, { min: 0 }),
  )

  return computed((): ChartDef[] => [
    {
      id: 'evChart',
      icon: CHART_ICONS.evChart,
      title: t('vehicle.evSoc'),
      description: t('statistics.chartDesc.evChart'),
      vehicleApplicable: hasLargeEv.value,
      applicable: hasLargeEv.value && hasData.value,
      type: 'line',
      data: evChartData.value,
      options: percentOptions.value,
    },
    {
      id: 'tyreChart',
      icon: CHART_ICONS.tyreChart,
      title: t('vehicle.tyres'),
      description: t('statistics.chartDesc.tyreChart', {
        low: units.value.measure('pressure', 2)!.value,
        high: units.value.measure('pressure', 3)!.value,
        unit: units.value.symbol('pressure'),
      }),
      vehicleApplicable: true,
      applicable: hasData.value,
      type: 'line',
      data: tyreChartData.value,
      options: pressureOptions.value,
    },
    {
      id: 'hybridSocChart',
      icon: CHART_ICONS.hybridSocChart,
      title: t('statistics.hybridSocChart'),
      description: t('statistics.chartDesc.hybridSocChart'),
      vehicleApplicable: isHybrid.value,
      applicable: isHybrid.value && hasData.value,
      type: 'line',
      data: hybridSocChartData.value,
      options: hybridSocOptions.value,
    },
    {
      id: 'dailyKwhChart',
      icon: reportsFuelCounter.value ? 'gas-pump' : CHART_ICONS.dailyKwhChart,
      title: reportsFuelCounter.value
        ? t(`statistics.fuelChart.${grouping.value}`, { unit: units.value.symbol('volume') })
        : t(`statistics.energyChart.${grouping.value}`),
      description: t(
        reportsFuelCounter.value
          ? 'statistics.chartDesc.dailyFuelChart'
          : 'statistics.chartDesc.dailyKwhChart',
        {
          unit: units.value.symbol(efficiencyQuantity.value),
          min: units.value.format('distance', MIN_EFFICIENCY_DISTANCE_KM, { decimals: 0 }),
        },
      ),
      vehicleApplicable: countsDailyEnergy.value,
      applicable: countsDailyEnergy.value && counterScale.value.factor !== null && hasData.value,
      type: 'bar',
      data: dailyEnergyChartData.value,
      options: kwhOptions.value,
    },
    {
      id: 'temperatureChart',
      icon: CHART_ICONS.temperatureChart,
      title: t(
        reportsFuelCounter.value
          ? 'statistics.temperatureChart.fuel'
          : 'statistics.temperatureChart.energy',
      ),
      description: t('statistics.chartDesc.temperatureChart', {
        unit: units.value.symbol(efficiencyQuantity.value),
        min: units.value.format('distance', MIN_EFFICIENCY_DISTANCE_KM, { decimals: 0 }),
      }),
      vehicleApplicable: countsDailyEnergy.value,
      applicable:
        countsDailyEnergy.value && counterScale.value.factor !== null && bands.value.length > 0,
      type: 'bar',
      data: temperatureChartData.value,
      options: temperatureOptions.value,
    },
    {
      id: 'battery12vChart',
      icon: CHART_ICONS.battery12vChart,
      title: t('statistics.battery12vChart.title'),
      description: t('statistics.chartDesc.battery12vChart'),
      vehicleApplicable: true,
      applicable: hasBatteryLows.value,
      type: 'line',
      data: battery12vChartData.value,
      options: voltOptions.value,
    },
  ])
}

/** A dialog's own chart, and whether the car reported anything for it in the period. */
export type HistoryChart = Pick<ChartDef, 'title' | 'icon' | 'type' | 'data' | 'options'> & {
  hasReadings: boolean
}

/**
 * The tank's or the battery's level on its own, one point per day, week or month, drawn as the
 * statistics page draws it: what the car diagram's level dialog shows.
 */
export function useLevelChart(
  buckets: Ref<StatsBucket[]>,
  grouping: Ref<StatsGrouping>,
  level: Ref<LevelKind>,
): Ref<HistoryChart> {
  const { t } = useI18n()
  const { labels, chartOptions, levelDataset } = useChartFrame(buckets, grouping)
  const options = computed(() => chartOptions(2.6, false, PERCENT_AXIS))

  return computed((): HistoryChart => {
    const series = LEVEL_SERIES[level.value]
    const dataset = levelDataset(level.value, true)
    return {
      title: t(series.labelKey),
      icon: series.icon,
      type: 'line',
      data: { labels: labels.value, datasets: [dataset] },
      options: options.value,
      hasReadings: dataset.data.some((v) => v !== null),
    }
  })
}

// Where the temperature axis may start and end, in whole steps of the shown unit.
const DEGREES_STEP = 5

/**
 * How cold and how warm it got outside, one band per day, week or month, for the car diagram's
 * temperature dialog. Once it got cold enough for ice, the level that starts at is drawn across it.
 */
export function useOutsideTemperatureChart(
  buckets: Ref<StatsBucket[]>,
  grouping: Ref<StatsGrouping>,
): Ref<HistoryChart> {
  const { t } = useI18n()
  const units = useUnits()
  const { labels, chartOptions, chartTheme } = useChartFrame(buckets, grouping)

  return computed((): HistoryChart => {
    const u = units.value
    const shown = (celsius: number | null) =>
      celsius === null ? null : roundTo2(u.convert('temperature', celsius))
    const lows = bucketLowest(buckets.value, (d) => d.exteriorTemperatureLow ?? null)
    const highs = bucketHighest(buckets.value, (d) => d.exteriorTemperatureHigh ?? null)
    const icy = lows.some((low) => low !== null && low <= FREEZING_C)
    const drawn = [...lows, ...highs].filter((c) => c !== null).map((c) => shown(c)!)
    const min = drawn.length ? Math.floor(Math.min(...drawn) / DEGREES_STEP) * DEGREES_STEP : 0
    const max = drawn.length ? Math.ceil(Math.max(...drawn) / DEGREES_STEP) * DEGREES_STEP : 0
    const unit = u.symbol('temperature')

    return {
      title: t('temperatureHistory.monthTitle', { days: buckets.value.length }),
      icon: 'calendar-days',
      type: 'line',
      data: {
        labels: labels.value,
        datasets: [
          // Filled down to the next series: the band between the two.
          {
            ...lineDataset(
              `${t('temperatureHistory.warmest')} (${unit})`,
              highs.map(shown),
              chartTheme.value.color(WARM_COLOR),
              TEMPERATURE_BAND_FILL,
            ),
            fill: '+1',
          },
          lineDataset(
            `${t('temperatureHistory.coldest')} (${unit})`,
            lows.map(shown),
            chartTheme.value.color(COLD_COLOR),
          ),
          ...(icy
            ? [
                thresholdDataset(
                  t('temperatureHistory.ice', {
                    degrees: u.format('temperature', FREEZING_C, { decimals: 0 }),
                  }),
                  shown(FREEZING_C)!,
                  labels.value.length,
                  chartTheme.value.color(WARNING_COLOR),
                ),
              ]
            : []),
        ],
      },
      // Its height comes from the stylesheet: a legend of three rows would leave a phone no chart.
      options: {
        ...chartOptions(2.3, true, { min, max: Math.max(max, min + DEGREES_STEP) }),
        maintainAspectRatio: false,
      },
      hasReadings: drawn.length > 0,
    }
  })
}
