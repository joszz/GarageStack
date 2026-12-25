import { onMounted, watch } from 'vue'
import { useVehicleStore } from '@/stores/vehicle'

/**
 * Loads what a page or section shows of the active car: `load` runs for the car there is as it
 * opens, or else for the first one to come in, and again for each car after that. Once per car,
 * where fetching on mount as well as on the car's arrival asked for everything twice on the first
 * page opened. `reload` asks for the same car again, for example when the server is back.
 */
export function useCarLoad(load: (vin: string) => unknown) {
  const vehicleStore = useVehicleStore()

  watch(
    () => vehicleStore.activeVin,
    (vin) => {
      if (vin) void load(vin)
    },
    { immediate: true },
  )
  // Opened by its address, no other page has asked for the cars yet.
  onMounted(() => vehicleStore.fetchVehicles())

  async function reload() {
    const before = vehicleStore.activeVin
    await vehicleStore.fetchVehicles()
    // Another car loads through the watch.
    if (before && before === vehicleStore.activeVin) await load(before)
  }

  return { reload }
}
