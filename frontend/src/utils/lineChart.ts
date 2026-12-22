import type { ChartData, ChartDataset, ChartOptions } from 'chart.js'
import type { ChartTheme } from '@/composables/useChartTheme'
import { numberLocale } from './format'

/** A line chart as StatsChartCard takes it. */
export interface LineChart {
  data: ChartData<'line'>
  options: ChartOptions<'line'>
}

/** How the value axis of a {@link singleLineChart} differs from a plain one. */
export interface LineChartAxis {
  /** The lowest value shown, such as 0 for a speed; the data's own lowest when left out. */
  min?: number
  /** Start at zero unless a value lies below it. */
  beginAtZero?: boolean
  /** Decimals the axis labels keep; 0 for whole numbers only. */
  precision?: number
  /** A unit written along the axis, such as kW. */
  title?: string
}

/**
 * One series as a line chart, in the look every single-line chart of a trip, a charge or a route
 * shares: no legend, no animation, a tooltip for the point under the pointer, at most five labels
 * along the bottom, and a smooth line without dots unless `series` asks for them.
 */
export function singleLineChart(
  theme: ChartTheme,
  labels: string[],
  series: ChartDataset<'line'>,
  axis: LineChartAxis = {},
): LineChart {
  const lines = { grid: { color: theme.grid }, border: { color: theme.grid } }
  return {
    data: {
      labels,
      datasets: [{ tension: 0.3, pointRadius: 0, pointHoverRadius: 4, ...series }],
    },
    options: {
      locale: numberLocale(),
      responsive: true,
      // Its height comes from the stylesheet, the same beside a list and in a dialog: by aspect
      // ratio a wide screen made it 500 px tall.
      maintainAspectRatio: false,
      animation: false,
      interaction: { mode: 'index', intersect: false },
      plugins: { legend: { display: false } },
      scales: {
        x: {
          ...lines,
          ticks: { color: theme.text, maxRotation: 0, autoSkip: true, maxTicksLimit: 5 },
        },
        y: {
          ...lines,
          ...(axis.min !== undefined && { min: axis.min }),
          ...(axis.beginAtZero && { beginAtZero: true }),
          ticks: {
            color: theme.text,
            ...(axis.precision !== undefined && { precision: axis.precision }),
          },
          ...(axis.title && { title: { display: true, text: axis.title, color: theme.text } }),
        },
      },
    },
  }
}
