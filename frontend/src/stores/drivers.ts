import { defineStore } from 'pinia'
import { ref } from 'vue'
import { useCarRequests } from '@/composables/useCarRequests'
import {
  driversApi,
  type DriverPhone,
  type VehicleDriver,
  type VehicleDrivers,
  type VehicleDriverChange,
  type VehicleDriverInput,
} from '@/services/driversApi'

export const useDriversStore = defineStore('drivers', () => {
  const drivers = ref<VehicleDriver[]>([])
  const phones = ref<DriverPhone[]>([])
  const loadError = ref<Error | null>(null)
  const actionError = ref<Error | null>(null)
  /**
   * Counts the changes saved, each of which may have labelled trips again: the trip log page
   * reloads on it, whether the change came from the settings or from the trip log.
   */
  const revision = ref(0)
  // The drivers belong to one car: dropped when the user picks another.
  const { loading, forCar } = useCarRequests(() => {
    drivers.value = []
    phones.value = []
  })

  function take(list: VehicleDrivers) {
    drivers.value = list.drivers
    phones.value = list.phones
  }

  async function fetchDrivers(vin: string) {
    await forCar(vin, loadError, () => driversApi.list(vin), take)
  }

  /** Adds a driver, or replaces the one with `id`; null with `actionError` set when it failed. */
  async function saveDriver(
    vin: string,
    input: VehicleDriverInput,
    id?: number,
  ): Promise<VehicleDriverChange | null> {
    let change: VehicleDriverChange | null = null
    await forCar(
      vin,
      actionError,
      async () => {
        change =
          id === undefined
            ? await driversApi.create(vin, input)
            : await driversApi.update(vin, id, input)
        revision.value++
        return driversApi.list(vin)
      },
      take,
    )
    return change
  }

  async function removeDriver(vin: string, id: number): Promise<VehicleDriverChange | null> {
    let change: VehicleDriverChange | null = null
    await forCar(
      vin,
      actionError,
      async () => {
        change = await driversApi.remove(vin, id)
        revision.value++
        return driversApi.list(vin)
      },
      take,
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
