import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { useVehicleStore } from '@/stores/vehicle'
import { SEAT_LEVEL_MAX } from '@/utils/climate'

/**
 * What the active car's seat heating can be switched to remotely, for the climate popup and the
 * schedule form. A car that only switches it on and off gets off and on; one MG offers no remote
 * seat heating for (the server says 0) gets no control, though the level the car reports can
 * still be read. Before the car is known, all levels are offered.
 */
export function useSeatHeating() {
  const { t } = useI18n()
  const vehicleStore = useVehicleStore()

  const maxLevel = computed(() => vehicleStore.activeVehicle?.seatHeatingMaxLevel ?? SEAT_LEVEL_MAX)
  const switchable = computed(() => maxLevel.value > 0)

  // Every level the car can report, which a car without remote seat heating still does.
  const levelLabels = computed(() => [
    t('control.seat.off'),
    t('control.seat.low'),
    t('control.seat.medium'),
    t('control.seat.high'),
  ])

  /** The control's ticks: off and on for on/off heating, else off and the three levels. */
  const labels = computed(() =>
    maxLevel.value === 1 ? [t('control.seat.off'), t('control.seat.on')] : levelLabels.value,
  )

  /** A level as the control names it: "On" for on/off heating, else its level. */
  function text(level: number): string {
    return labels.value[level] ?? levelLabels.value[level] ?? ''
  }

  /** A reported or saved level within what the control goes up to. */
  function fit(level: number | null | undefined): number {
    return Math.min(level ?? 0, maxLevel.value)
  }

  return { maxLevel, switchable, labels, text, fit }
}
