import { computed, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { ApiError } from '@/services/apiCore'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { usePush, type UsePushOptions } from '@/composables/usePush'
import type { VehicleExclusions } from '@/utils/notificationCategories'

/** What this device tells the server about the notification types it wants, read as they are now. */
export function notificationPushOptions(
  settings: ReturnType<typeof useUiSettingsStore>,
): UsePushOptions {
  return {
    excludedCategories: () => settings.notificationTypeExclusions,
    includedCategories: () => settings.notificationTypeInclusions,
    excludedCategoriesByVehicle: () => settings.notificationTypeExclusionsByVehicle,
  }
}

// The types off for each car as one sorted string, whatever order they were switched in.
function vehicleExclusionsKey(byVehicle: VehicleExclusions): string {
  return Object.keys(byVehicle)
    .sort()
    .map((vehicleId) => `${vehicleId}:${[...(byVehicle[vehicleId] ?? [])].sort().join()}`)
    .join(';')
}

// Keeps this device's push subscription in step with its settings. The push switch subscribes and
// unsubscribes; the notification-type checklist only tells the server which types to leave out,
// so ticking a box never brings up a permission prompt or turns push back on.
export function useNotificationPushSync() {
  const { t } = useI18n()
  const settings = useUiSettingsStore()
  const { pushSupported, pushState, pushError, togglePush, syncExclusions } = usePush(
    notificationPushOptions(settings),
  )

  const showPermissionDeniedNotice = computed(() => pushSupported && pushState.value === 'denied')
  // The server's own reason when it gave one, as another try will not get past that. What the
  // browser or the connection reports says nothing a person could act on.
  const errorMessage = useErrorMessage()
  const subscribeFailedNotice = computed(() => {
    const error = pushSupported ? pushError.value : null
    if (!error) return null
    return error instanceof ApiError && error.code ? errorMessage(error) : t('push.subscribeFailed')
  })

  // Asks for permission the first time it is switched on.
  const pushEnabled = computed({
    get: () => pushState.value === 'subscribed',
    set: (enabled: boolean) => {
      if (enabled !== (pushState.value === 'subscribed')) void togglePush()
    },
  })

  // Nothing to switch while the browser is still being asked what it holds, or once it refused.
  const pushSwitchDisabled = computed(
    () => pushState.value === 'unknown' || pushState.value === 'denied',
  )

  if (pushSupported) {
    // As a sorted string, so only a change in which types are off, or on, reaches the server.
    watch(
      () =>
        `${[...settings.notificationTypeExclusions].sort().join()}|${[...settings.notificationTypeInclusions].sort().join()}|${vehicleExclusionsKey(settings.notificationTypeExclusionsByVehicle)}`,
      () => void syncExclusions(),
    )
  }

  return {
    pushSupported,
    pushEnabled,
    pushSwitchDisabled,
    showPermissionDeniedNotice,
    subscribeFailedNotice,
  }
}
