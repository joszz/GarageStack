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
  // Until the gateway answers, as the request itself returns at once and the car takes up to ~30s.
  // Asked of the store, so a refresh sent from another screen turns this button's icon too.
  const running = computed(
    () =>
      vehicleStore.loading ||
      sending.value === 'refresh' ||
      vehicleStore.isAwaitingAnswer('refresh'),
  )
  // The icon turns from the press to the end of a whole turn after the answer, and a second press
  // waits for it.
  const { spinning: refreshing, start: startSpin } = useSpin(() => running.value)
  const disabled = computed(() => refreshing.value || !vin.value)

  function refresh() {
    if (!vin.value) return
    startSpin()
    send(vin.value, 'refresh', 'force')
  }

  return { canRefresh, refreshing, disabled, refresh }
}
