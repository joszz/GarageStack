import { computed } from 'vue'
import { useVehicleStore } from '@/stores/vehicle'

/** The voltage the server warns a parked car's 12 V battery below, until the car's own is known. */
export const DEFAULT_AUX_BATTERY_LOW_VOLT = 12.0

/**
 * The 12 V battery's warning level: the car's own setting, or the deployment's default, as the
 * low-12V notification uses it. Null while that warning is switched off (0). The car's settings
 * are only loaded by the settings page, so {@link ensureLoaded} fetches them when missing.
 */
export function useAuxBatteryWarning() {
  const vehicleStore = useVehicleStore()

  const volts = computed((): number | null => {
    const settings = vehicleStore.vehicleSettings
    const level = settings
      ? (settings.values.auxBatteryLowVolt ?? settings.defaults.auxBatteryLowVolt)
      : DEFAULT_AUX_BATTERY_LOW_VOLT
    return level !== null && level > 0 ? level : null
  })

  async function ensureLoaded(vin: string): Promise<void> {
    if (vehicleStore.vehicleSettings) return
    try {
      await vehicleStore.fetchSettings(vin)
    } catch {
      // Offline or refused: the default level stands.
    }
  }

  return { volts, ensureLoaded }
}
