import { computed, type Ref } from 'vue'
import { useI18n } from 'vue-i18n'
import type { TemperaturePoint } from '@/services/vehicleApi'
import { formatDateTime } from '@/utils/format'
import { lineChart } from '@/utils/lineChart'
import { useChartTheme } from './useChartTheme'
import { useUnits } from './useUnits'

// "Mon 14:30": two days of times alone would show every one of them twice.
const WEEKDAY_TIME: Intl.DateTimeFormatOptions = {
  weekday: 'short',
  hour: '2-digit',
  minute: '2-digit',
}

/**
 * The temperature in and outside the car over its last days, as a line chart for StatsChartCard.
 * Null when the car reported neither. The half hours it slept through are bridged by a straight line.
 */
export function useTemperatureCurveChart(points: Ref<readonly TemperaturePoint[]>) {
  const { t } = useI18n()
  const units = useUnits()
  const chartTheme = useChartTheme()

  return computed(() => {
    const all = points.value
    const u = units.value
    const series = [
      {
        label: t('vehicle.temperature.inside'),
        read: (p: TemperaturePoint) => p.interiorTemperature,
        color: chartTheme.value.color('--series-3'),
      },
      {
        label: t('vehicle.temperature.outside'),
        read: (p: TemperaturePoint) => p.exteriorTemperature,
        color: chartTheme.value.color('--series-1'),
      },
    ].filter(({ read }) => all.some((p) => read(p) !== null))
    if (!series.length) return null

    return lineChart(
      chartTheme.value,
      all.map((p) => formatDateTime(p.at, WEEKDAY_TIME)),
      series.map(({ label, read, color }) => ({
        label: `${label} (${u.symbol('temperature')})`,
        data: all.map((p) => {
          const celsius = read(p)
          return celsius === null ? null : Math.round(u.convert('temperature', celsius) * 10) / 10
        }),
        borderColor: color,
        backgroundColor: 'transparent',
        spanGaps: true,
      })),
    )
  })
}
