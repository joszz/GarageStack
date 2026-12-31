import { computed, type Ref } from 'vue'
import { useI18n } from 'vue-i18n'
import type { ElevationReading } from '@/services/tripLogApi'
import { downsample } from '@/utils/downsample'
import { formatTime } from '@/utils/format'
import { singleLineChart } from '@/utils/lineChart'
import { useChartTheme } from './useChartTheme'
import { useUnits } from './useUnits'
import { MAX_SPEED_CHART_POINTS } from './useTripSpeedChart'

/**
 * The height over the course of one trip, as a line chart for StatsChartCard, in metres or feet
 * as the distances are. Null with fewer than two readings, so the panel leaves the chart out.
 * The axis follows the heights rather than starting at zero: a drive between 2 and 9 metres
 * would otherwise be a flat line along the bottom.
 */
export function useTripElevationChart(readings: Ref<readonly ElevationReading[]>) {
  const { t } = useI18n()
  const units = useUnits()
  const chartTheme = useChartTheme()

  return computed(() => {
    if (readings.value.length < 2) return null

    const shown = downsample([...readings.value], MAX_SPEED_CHART_POINTS)
    return singleLineChart(
      chartTheme.value,
      shown.map((r) => formatTime(r.recordedAt)),
      {
        label: `${t('tripLog.detail.elevation')} (${units.value.symbol('elevation')})`,
        data: shown.map((r) => Math.round(units.value.convert('elevation', r.elevationM))),
        borderColor: chartTheme.value.color('--chart-elevation'),
        backgroundColor: chartTheme.value.color('--chart-elevation', 0.14),
        fill: 'start',
      },
      { precision: 0 },
    )
  })
}
