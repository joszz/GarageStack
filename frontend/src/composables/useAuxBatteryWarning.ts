import { computed } from 'vue'
import { useVehicleStore } from '@/stores/vehicle'

/** The voltage the server warns a parked car's 12 V battery below, until the car's own is known. */
export const DEFAULT_AUX_BATTERY_LOW_VOLT = 12.0

/**
 * How far below its warning level a 12 V battery is very low rather than low. The low-12V
 * notification warns again after the same drop (Low12VRewarnDropVolt in the Worker).
 */
export const AUX_BATTERY_VERY_LOW_DROP_VOLT = 0.3

export type AuxBatteryLevel = 'ok' | 'low' | 'veryLow'

/**
 * The 12 V battery's warning level: the car's own setting, or the deployment's default, as the
 * low-12V notification uses it. Null while that warning is switched off (0).
 */
export function useAuxBatteryWarning() {
  const vehicleStore = useVehicleStore()

  const volts = computed((): number | null => {
    const level = vehicleStore.activeVehicle?.auxBatteryLowVolt ?? DEFAULT_AUX_BATTERY_LOW_VOLT
    return level > 0 ? level : null
  })

  /** How a voltage the battery has held stands against that level. */
  function levelOf(sustained: number | null): AuxBatteryLevel {
    if (volts.value === null || sustained === null || sustained >= volts.value) return 'ok'
    // In the tenths the car reports, so 12.0 to 11.7 is the 0.3 it reads as.
    const drop = Math.round((volts.value - sustained) * 10) / 10
    return drop >= AUX_BATTERY_VERY_LOW_DROP_VOLT ? 'veryLow' : 'low'
  }

  return { volts, levelOf }
}
