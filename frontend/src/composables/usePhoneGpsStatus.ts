import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { dawarichApi, type PhoneGpsStatus } from '@/services/dawarichApi'
import { formatDateTime } from '@/utils/format'

// One answer for the whole app: the trip log, the settings and the connection dialog show it.
const status = ref<PhoneGpsStatus | null>(null)

/**
 * Whether phone GPS stands still because Dawarich does not work, which otherwise shows nowhere: the
 * trips only stay without the phone's route. Each place showing it asks anew as it opens.
 */
export function usePhoneGpsStatus() {
  const { t } = useI18n()

  async function refresh() {
    try {
      status.value = await dawarichApi.fusion()
    } catch {
      // Offline, or an API older than the endpoint: keep what is known.
    }
  }

  const paused = computed(() => status.value?.paused != null)
  const waitingTrips = computed(() => status.value?.waitingTrips ?? 0)

  /** Since when and why, and what becomes of the trips meanwhile; null while it works. */
  const message = computed(() => {
    const pause = status.value?.paused
    if (!pause) return null
    const reason = t(`dawarich.paused.${pause.reason}`, { since: formatDateTime(pause.since) })
    return `${reason} ${t('dawarich.paused.waiting', waitingTrips.value)}`
  })

  return { paused, waitingTrips, message, refresh }
}
