import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { useVehicleStore } from '@/stores/vehicle'
import { useNow } from '@/composables/useNow'
import { useRelativeTime } from '@/composables/useRelativeTime'
import { formatDateTime } from '@/utils/format'
import { dataFreshness, lastReportAt, type DataFreshness } from '@/utils/dataFreshness'

const DAY_MS = 86_400_000

/**
 * How old the car's data is, for the menu's info button and the dialogs it opens: when the car
 * last reported, how fresh that is, and times written out as a date with how long ago beside it.
 * A page left open ages without any new data to recompute it, so the clock moves every minute.
 */
export function useDataFreshness() {
  const { t } = useI18n()
  const vehicleStore = useVehicleStore()
  const now = useNow()
  const { relativeTime } = useRelativeTime()

  const reportedAt = computed(() => {
    const status = vehicleStore.currentStatus
    return status ? lastReportAt(status) : null
  })

  const freshness = computed<DataFreshness>(() =>
    reportedAt.value ? dataFreshness(reportedAt.value, now.value) : 'fresh',
  )

  /** "28 Nov, 21:20 (2h ago)"; past a day only the date, which is what the relative time says too. */
  function describeTime(at: Date | string | null | undefined): string | null {
    if (!at) return null
    const date = typeof at === 'string' ? new Date(at) : at
    const time = formatDateTime(date, {
      month: 'short',
      day: 'numeric',
      hour: '2-digit',
      minute: '2-digit',
    })
    if (now.value - date.getTime() >= DAY_MS) return time
    return t('carStatus.withRelative', { time, relative: relativeTime(date) })
  }

  return { reportedAt, freshness, describeTime }
}
