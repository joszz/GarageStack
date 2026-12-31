import type { ChartData } from 'chart.js'
import { numberLocale } from './format'

type Translate = (key: string, params: Record<string, string>) => string

// At most two decimals, which the 12 V battery's voltage needs, and none where there are none.
const inWords = (value: number) =>
  value.toLocaleString(numberLocale(), { maximumFractionDigits: 2 })

/** A value as Chart.js takes it: a number, a point with one, or a gap. */
function valueOf(point: unknown): number | null {
  const value =
    typeof point === 'object' && point !== null && 'y' in point
      ? (point as { y: unknown }).y
      : point
  return typeof value === 'number' && Number.isFinite(value) ? value : null
}

/**
 * What a chart shows, in words: a canvas is one picture to a screen reader. Each series with its
 * lowest and highest value and where those are, or just the value of a level drawn straight across.
 */
export function chartSummary(data: ChartData<'line' | 'bar'>, t: Translate): string {
  const labels = (data.labels ?? []).map(String)
  const series = data.datasets.flatMap((dataset) => {
    let low: { value: number; at: string } | null = null
    let high: { value: number; at: string } | null = null
    dataset.data.forEach((point, index) => {
      const value = valueOf(point)
      if (value === null) return
      const at = labels[index] ?? ''
      if (!low || value < low.value) low = { value, at }
      if (!high || value > high.value) high = { value, at }
    })
    if (!low || !high) return []
    // Assigned in the callback, which the compiler does not follow.
    const { value: lowest, at: lowestAt } = low as { value: number; at: string }
    const { value: highest, at: highestAt } = high as { value: number; at: string }
    const text =
      lowest === highest
        ? inWords(lowest)
        : t('common.chart.extremes', {
            low: inWords(lowest),
            lowAt: lowestAt,
            high: inWords(highest),
            highAt: highestAt,
          })
    return [dataset.label ? `${dataset.label}: ${text}` : text]
  })
  return series.join('. ')
}
