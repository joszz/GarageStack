import { watch } from 'vue'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { useVehicleStore } from '@/stores/vehicle'
import { resyncPushSubscription } from '@/composables/usePush'
import { notificationPushOptions } from '@/composables/useNotificationPushSync'
import { tidyVehicleExclusions } from '@/utils/notificationCategories'

/**
 * Keeps this device's per-car notification types in step with the cars on the account, whichever
 * page is open: a car that left takes its list with it, and with one car left its list becomes
 * the device's own, which the checklist shows (see tidyVehicleExclusions). The server hears of it
 * at once, so its pushes leave out what the checklist says and nothing else.
 */
export function useVehicleNotificationTidy() {
  const settings = useUiSettingsStore()
  const vehicleStore = useVehicleStore()

  watch(
    () => vehicleStore.vehicles.map((v) => v.id).join(),
    () => {
      const tidied = tidyVehicleExclusions(
        {
          exclusions: settings.notificationTypeExclusions,
          inclusions: settings.notificationTypeInclusions,
          byVehicle: settings.notificationTypeExclusionsByVehicle,
        },
        vehicleStore.vehicles.map((v) => v.id),
      )
      if (!tidied) return
      settings.notificationTypeExclusions = [...tidied.exclusions]
      settings.notificationTypeInclusions = [...tidied.inclusions]
      settings.notificationTypeExclusionsByVehicle = Object.fromEntries(
        Object.entries(tidied.byVehicle).map(([id, types]) => [id, [...types]]),
      )
      void resyncPushSubscription(notificationPushOptions(settings))
    },
    { immediate: true },
  )
}
