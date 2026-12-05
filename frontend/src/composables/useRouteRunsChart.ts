import { computed, type Ref } from 'vue'
import { useI18n } from 'vue-i18n'
import type { ChartData, ChartOptions } from 'chart.js'
import type { TripLogEntry } from '@/services/tripLogApi'
import type { CounterScale } from '@/utils/energy'
import { runEfficiency } from '@/utils/favouriteRoutes'
import { tripDurationMs } from '@/utils/tripLog'
import { formatDate, numberLocale } from '@/utils/format'
import { useChartTheme } from './useChartTheme'
import { useUnits } from './useUnits'

const DURATION_COLOR = '#3b82f6'
const CONSUMPTION_COLOR = '#10b981'

export interface RouteRunsChart {
  data: ChartData<'line'>
  options: ChartOptions<'line'>
}

/**
 * How a favourite route's runs compare over time, oldest first, as line charts for
 * StatsChartCard: the minutes each run took, and what each used per distance. Each is null with
 * fewer than two runs to compare, and the consumption also when no run reports the car's counter.
 */
export function useRouteRunsChart(runs: Ref<readonly TripLogEntry[]>, scale: Ref<CounterScale>) {
  const { t } = useI18n()
  const units = useUnits()
  const chartTheme = useChartTheme()

  function chart(label: string, color: string, values: (number | null)[]): RouteRunsChart {
    const { text, grid } = chartTheme.value
    const axis = { grid: { color: grid }, border: { color: grid } }
    return {
      data: {
        labels: runs.value.map((run) => formatDate(run.startedAt)),
        datasets: [
          {
            label,
            data: values,
            borderColor: color,
            backgroundColor: color,
            tension: 0.3,
            spanGaps: true,
            pointRadius: 3,
            pointHoverRadius: 5,
          },
        ],
      },
      options: {
        locale: numberLocale(),
        responsive: true,
        // Its height comes from the stylesheet (listDetail.css) rather than from its width.
        maintainAspectRatio: false,
        animation: false,
        interaction: { mode: 'index', intersect: false },
        plugins: { legend: { display: false } },
        scales: {
          x: { ...axis, ticks: { color: text, maxRotation: 0, autoSkip: true, maxTicksLimit: 5 } },
          y: { ...axis, beginAtZero: true, ticks: { color: text } },
        },
      },
    }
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
