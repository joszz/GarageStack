import { computed, ref, watch, type Ref } from 'vue'
import { vehicleApi, type DailyStat } from '@/services/vehicleApi'
import { useVehicleStore } from '@/stores/vehicle'
import { browserTimeZone, localDateKey } from '@/utils/dates'
import { bucketDays } from '@/utils/statistics'
import type { StatsGrouping } from '@/utils/statsPeriod'
import { useAsyncRequest } from './useAsyncRequest'

/** The month a history dialog on the dashboard looks back over. */
export const HISTORY_DAYS = 30

/** The daily statistics of the last `days` days up to today, in the browser's time zone. */
export function recentDailyStats(vin: string, days: number = HISTORY_DAYS): Promise<DailyStat[]> {
  const today = new Date()
  const first = new Date(today.getFullYear(), today.getMonth(), today.getDate() - days + 1)
  return vehicleApi.dailyStats(vin, localDateKey(first), localDateKey(today), browserTimeZone())
}

/**
 * What a history dialog opened from the dashboard shows: `load` read again for the car on screen
 * each time the dialog opens, and the days in it bucketed one per day, as the statistics page
 * buckets them, for that page's own charts.
 */
export function useHistoryDays<T>(
  open: () => boolean,
  load: (vin: string) => Promise<T>,
  daysOf: (data: T) => readonly DailyStat[],
) {
  const vehicleStore = useVehicleStore()
  const data = ref<T | null>(null) as Ref<T | null>
  const { loading, error, run } = useAsyncRequest()

  watch(open, (isOpen) => {
    const vin = vehicleStore.activeVin
    if (!isOpen || !vin) return
    void run(
      () => load(vin),
      (result) => (data.value = result),
    )
  })

  const grouping = ref<StatsGrouping>('day')
  const days = computed(() => (data.value === null ? [] : daysOf(data.value)))
  const buckets = computed(() => bucketDays(days.value, grouping.value))

  return { data, days, loading, loadError: error, grouping, buckets }
}
