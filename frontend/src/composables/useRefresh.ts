import { computed } from 'vue'
import { useVehicleStore } from '@/stores/vehicle'
import { useVehicleCommand } from '@/composables/useVehicleCommand'
import { useConnection } from '@/composables/useConnection'
import { useSpin } from '@/composables/useSpin'

/**
 * Asking the car for fresh data: the menu's "Fetched" button. Offered only while the server can be
 * reached, as no command gets to the car without it, and held back while a refresh is already
 * running or no car is chosen.
 */
export function useRefresh() {
  const vehicleStore = useVehicleStore()
  const { sending, send } = useVehicleCommand()
  const connection = useConnection()

  const vin = computed(() => vehicleStore.activeVin)
  const canRefresh = computed(() => connection.reachable)
  const running = computed(() => vehicleStore.loading || sending.value === 'refresh')
  // The command is out in a moment, so the icon turns from the press to the end of a whole turn,
  // and a second press waits for it.
  const { spinning: refreshing, start: startSpin } = useSpin(() => running.value)
  const disabled = computed(() => refreshing.value || !vin.value)

  function refresh() {
    if (!vin.value) return
    startSpin()
    send(vin.value, 'refresh', 'force')
  }

  return { canRefresh, refreshing, disabled, refresh }
}
