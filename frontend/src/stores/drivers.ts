import { defineStore } from 'pinia'
import { ref, watch } from 'vue'
import { useLoadingTracker } from '@/composables/useLoadingTracker'
import { useVehicleStore } from '@/stores/vehicle'
import {
  driversApi,
  type DriverPhone,
  type VehicleDriver,
  type VehicleDriverChange,
  type VehicleDriverInput,
} from '@/services/driversApi'

export const useDriversStore = defineStore('drivers', () => {
  const drivers = ref<VehicleDriver[]>([])
  const phones = ref<DriverPhone[]>([])
  const { loading, withLoading } = useLoadingTracker()
  const loadError = ref<Error | null>(null)
  const actionError = ref<Error | null>(null)
  /**
   * Counts the changes saved, each of which may have labelled trips again: the trip log page
   * reloads on it, whether the change came from the settings or from the trip log.
   */
  const revision = ref(0)
  // The drivers belong to one car: dropped when the user picks another, and an answer for the car
  // switched away from is not kept.
  const vehicleStore = useVehicleStore()
  watch(
    () => vehicleStore.switchCount,
    () => {
      drivers.value = []
      phones.value = []
    },
  )

  async function load(vin: string) {
    const list = await driversApi.list(vin)
    if (vehicleStore.isForAnotherCar(vin)) return
    drivers.value = list.drivers
    phones.value = list.phones
  }

  async function fetchDrivers(vin: string) {
    await withLoading(loadError, () => load(vin), vehicleStore.whileCarShown(vin))
  }

  /** Adds a driver, or replaces the one with `id`; null with `actionError` set when it failed. */
  async function saveDriver(
    vin: string,
    input: VehicleDriverInput,
    id?: number,
  ): Promise<VehicleDriverChange | null> {
    let change: VehicleDriverChange | null = null
    await withLoading(
      actionError,
      async () => {
        change =
          id === undefined
            ? await driversApi.create(vin, input)
            : await driversApi.update(vin, id, input)
        revision.value++
        await load(vin)
      },
      vehicleStore.whileCarShown(vin),
    )
    return change
  }

  async function removeDriver(vin: string, id: number): Promise<VehicleDriverChange | null> {
    let change: VehicleDriverChange | null = null
    await withLoading(
      actionError,
      async () => {
        change = await driversApi.remove(vin, id)
        revision.value++
        await load(vin)
      },
      vehicleStore.whileCarShown(vin),
    )
    return change
  }

  return {
    drivers,
    phones,
    loading,
    loadError,
    actionError,
    revision,
    fetchDrivers,
    saveDriver,
    removeDriver,
  }
})
