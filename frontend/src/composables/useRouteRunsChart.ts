import { computed, type Ref } from 'vue'
import { useI18n } from 'vue-i18n'
import type { TripLogEntry } from '@/services/tripLogApi'
import type { CounterScale } from '@/utils/energy'
import { runEfficiency } from '@/utils/favouriteRoutes'
import { tripDurationMs } from '@/utils/tripLog'
import { formatDate } from '@/utils/format'
import { singleLineChart, type LineChart } from '@/utils/lineChart'
import { useChartTheme, type ChartColor } from './useChartTheme'
import { useUnits } from './useUnits'

const DURATION_COLOR = '--series-1'
const CONSUMPTION_COLOR = '--series-2'

export type RouteRunsChart = LineChart

/**
 * How a favourite route's runs compare over time, oldest first, as line charts for
 * StatsChartCard: the minutes each run took, and what each used per distance. Each is null with
 * fewer than two runs to compare, and the consumption also when no run reports the car's counter.
 */
export function useRouteRunsChart(runs: Ref<readonly TripLogEntry[]>, scale: Ref<CounterScale>) {
  const { t } = useI18n()
  const units = useUnits()
  const chartTheme = useChartTheme()

  // A dot per run: there are few of them, each one a drive of its own.
  function chart(label: string, token: ChartColor, values: (number | null)[]): RouteRunsChart {
    const color = chartTheme.value.color(token)
    return singleLineChart(
      chartTheme.value,
      runs.value.map((run) => formatDate(run.startedAt)),
      {
        label,
        data: values,
        borderColor: color,
        backgroundColor: color,
        spanGaps: true,
        pointRadius: 3,
        pointHoverRadius: 5,
      },
      { beginAtZero: true },
    )
  }

  const duration = computed((): RouteRunsChart | null => {
    if (runs.value.length < 2) return null
    const minutes = runs.value.map((run) => Math.round(tripDurationMs(run) / 60_000))
    return chart(`${t('routes.chart.duration')} (${t('common.min')})`, DURATION_COLOR, minutes)
  })

  const consumption = computed((): RouteRunsChart | null => {
    if (runs.value.length < 2) return null
    const used = runs.value.map((run) => runEfficiency(run, scale.value))
    const first = used.find((u) => u !== null)
    if (!first) return null
    const values = used.map((u) =>
      u === null ? null : Number(units.value.convert(u.quantity, u.metric).toFixed(1)),
    )
    return chart(
      `${t('routes.chart.consumption')} (${units.value.symbol(first.quantity)})`,
      CONSUMPTION_COLOR,
      values,
    )
  })

  return { duration, consumption }
}
