import { watch } from 'vue'
import { useAuthStore } from '@/stores/auth'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { useVehicleStore } from '@/stores/vehicle'
import { restorePushSubscription } from '@/composables/usePush'
import { notificationPushOptions } from '@/composables/useNotificationPushSync'

/**
 * Starts the notifications again that a sign-out stopped on this device, once someone is signed in
 * and the car is known. Both are asked for: the car stays in its store across a sign-out.
 */
export function usePushAfterSignIn() {
  const auth = useAuthStore()
  const settings = useUiSettingsStore()
  const vehicleStore = useVehicleStore()

  watch(
    () => (auth.isAuthenticated ? vehicleStore.activeVin : null),
    (vin) => {
      if (vin) void restorePushSubscription(notificationPushOptions(settings))
    },
    { immediate: true },
  )
}
