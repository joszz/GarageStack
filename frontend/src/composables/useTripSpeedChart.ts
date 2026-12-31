import { computed, type Ref } from 'vue'
import { useI18n } from 'vue-i18n'
import type { TripPoint } from '@/services/vehicleApi'
import { downsample } from '@/utils/downsample'
import { formatTime } from '@/utils/format'
import { singleLineChart } from '@/utils/lineChart'
import { useChartTheme } from './useChartTheme'
import { useUnits } from './useUnits'

/** More points than a panel's width has pixels for only slows the chart down. */
export const MAX_SPEED_CHART_POINTS = 200

/**
 * The speed over the course of one trip, as a line chart for StatsChartCard. Null when no fix
 * carried a speed, so the panel leaves the chart out rather than drawing an empty one.
 */
export function useTripSpeedChart(points: Ref<readonly TripPoint[] | null>) {
  const { t } = useI18n()
  const units = useUnits()
  const chartTheme = useChartTheme()

  return computed(() => {
    const all = points.value ?? []
    if (!all.some((p) => p.speed !== null)) return null

    const shown = downsample([...all], MAX_SPEED_CHART_POINTS)
    return singleLineChart(
      chartTheme.value,
      shown.map((p) => formatTime(p.recordedAt)),
      {
        label: `${t('tripLog.detail.speed')} (${units.value.symbol('speed')})`,
        data: shown.map((p) => (p.speed === null ? null : units.value.convert('speed', p.speed))),
        borderColor: chartTheme.value.color('--series-1'),
        backgroundColor: chartTheme.value.color('--series-1', 0.12),
        fill: true,
        spanGaps: true,
      },
      { min: 0 },
    )
  })
}
