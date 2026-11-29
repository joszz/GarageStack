import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { useVehicleStore } from '@/stores/vehicle'
import { formatNumber } from '@/utils/format'
import { climateRunMinutesOf, climateRunOptions, type ClimateRunMinutes } from '@/utils/climate'

/**
 * How long climate stays on, as the climate card and a climate schedule offer it: the lengths as
 * chips, and the one they start on, the car's own setting or else the server's default
 * (CLIMATE_RUN_MINUTES).
 */
export function useClimateRunLength() {
  const { t } = useI18n()
  const vehicleStore = useVehicleStore()

  const defaultMinutes = computed((): ClimateRunMinutes => {
    const settings = vehicleStore.vehicleSettings
    return climateRunMinutesOf(
      settings?.values.climateRunMinutes ?? settings?.defaults.climateRunMinutes,
    )
  })

  const options = computed(() =>
    climateRunOptions((minutes) =>
      t('control.climateRun.minutes', { minutes: formatNumber(minutes, 0) }),
    ),
  )

  /**
   * The default for `vin`, once its settings are in: they are only loaded by the settings page,
   * so they are fetched here when missing. Without them, the car's own 10 minutes.
   */
  async function loadDefault(vin: string): Promise<ClimateRunMinutes> {
    if (!vehicleStore.vehicleSettings) {
      try {
        await vehicleStore.fetchSettings(vin)
      } catch {
        // Offline or refused: the chips start on the car's own 10 minutes.
      }
    }
    return defaultMinutes.value
  }

  return { defaultMinutes, options, loadDefault }
}
