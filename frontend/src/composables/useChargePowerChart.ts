import { computed, type Ref } from 'vue'
import { useI18n } from 'vue-i18n'
import type { ChargeSessionPowerPoint } from '@/services/vehicleApi'
import { downsample } from '@/utils/downsample'
import { formatTime } from '@/utils/format'
import { singleLineChart } from '@/utils/lineChart'
import { useChartTheme } from './useChartTheme'

/** More points than a panel's width has pixels for only slows the chart down. */
export const MAX_POWER_CHART_POINTS = 200

/**
 * One charge session's power over time, as a line chart for StatsChartCard. Null until the curve
 * has loaded, or when the car reported no power during the session.
 */
export function useChargePowerChart(points: Ref<readonly ChargeSessionPowerPoint[] | null>) {
  const { t } = useI18n()
  const chartTheme = useChartTheme()

  return computed(() => {
    const all = points.value ?? []
    if (all.length === 0) return null

    const shown = downsample([...all], MAX_POWER_CHART_POINTS)
    return singleLineChart(
      chartTheme.value,
      shown.map((p) => formatTime(p.recordedAt)),
      {
        label: `${t('chargeHistory.power')} (kW)`,
        data: shown.map((p) => p.powerKw),
        borderColor: chartTheme.value.color('--chart-charge'),
        backgroundColor: chartTheme.value.color('--chart-charge', 0.12),
        fill: true,
      },
      { min: 0, title: 'kW' },
    )
  })
}
