import { defineStore, storeToRefs } from 'pinia'
import { computed, ref, shallowRef, watch } from 'vue'
import { rdwApi, type RdwStatus } from '@/services/rdwApi'
import { useFeaturesStore } from '@/stores/features'
import { useVehicleStore } from '@/stores/vehicle'
import { newestRequest } from '@/utils/newestRequest'

/**
 * The car's Dutch registration and what the RDW says about it. Where the deployment does not look
 * plates up (the features store), the plate field, the card and the notification type all stay
 * out of sight, the way the map leaves out a speed camera layer the deployment does not serve.
 */
export const useRdwStore = defineStore('rdw', () => {
  const features = useFeaturesStore()
  /** Null until the API has said what is switched on. */
  const { rdw: available } = storeToRefs(features)
  const status = shallowRef<RdwStatus | null>(null)
  const error = ref<Error | null>(null)
  // A caller asking for the car already being read shares that request; one for another car
  // (just switched to) sends its own.
  let inFlight: { vin: string; request: Promise<void> } | null = null
  const requests = newestRequest()
  // The car the status belongs to, so switching cars reads the other car's plate.
  let loadedVin: string | null = null
  // The plate belongs to one car: an answer for the car switched away from (a slow one, still on
  // its way) is not kept. Whether the deployment looks plates up is the same for every car.
  const vehicleStore = useVehicleStore()
  watch(
    () => vehicleStore.switchCount,
    () => {
      status.value = null
      error.value = null
      loadedVin = null
    },
  )

  /** Reads the plate and the lookup again, where the deployment looks plates up. */
  async function fetchStatus(vin: string) {
    if (available.value === false) return
    if (inFlight?.vin === vin) return inFlight.request
    const isNewest = requests.start()
    const request = (async () => {
      try {
        await features.load()
        if (!available.value) return
        const answer = await rdwApi.get(vin)
        if (vehicleStore.isForAnotherCar(vin)) return
        loadedVin = vin
        status.value = answer
        error.value = null
      } catch (e) {
        if (!vehicleStore.isForAnotherCar(vin)) error.value = e as Error
      } finally {
        if (isNewest()) inFlight = null
      }
    })()
    inFlight = { vin, request }
    return request
  }

  /** Reads the status the first time anything needs it. */
  async function ensureLoaded(vin: string) {
    if (available.value === false) return
    if (loadedVin !== vin) {
      // Another car's plate must not show while this one's is read.
      if (loadedVin !== null) status.value = null
      await fetchStatus(vin)
    }
  }

  /** Saves the plate as typed (blank removes it); the API normalises it and looks it up. Throws when refused. */
  async function setLicensePlate(vin: string, plate: string) {
    const answer = await rdwApi.setLicensePlate(vin, plate.trim() || null)
    if (vehicleStore.isForAnotherCar(vin)) return
    status.value = answer
    loadedVin = vin
  }

  /** Whether the RDW card has anything to show: the feature is on and a plate is set. */
  const hasPlate = computed(() => available.value === true && !!status.value?.licensePlate)

  return { available, status, error, hasPlate, fetchStatus, ensureLoaded, setLicensePlate }
})
