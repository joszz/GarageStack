import { watch, type Ref } from 'vue'
import { useLoadingTracker } from '@/composables/useLoadingTracker'
import { useVehicleStore } from '@/stores/vehicle'

/**
 * For a store whose data belongs to the car shown. `reset` empties it when the user picks another
 * car. `forCar` runs a request about one car and hands its answer to `apply` only while that car
 * is still the one shown, and keeps its failure in `errorRef` on the same terms: a slow answer, or
 * error, for the car switched away from never lands on the next one.
 */
export function useCarRequests(reset: () => void) {
  const vehicleStore = useVehicleStore()
  const { loading, withLoading } = useLoadingTracker()
  watch(() => vehicleStore.switchCount, reset)

  async function forCar<T>(
    vin: string,
    errorRef: Ref<Error | null>,
    request: () => Promise<T>,
    apply: (answer: T) => void | Promise<void>,
  ) {
    await withLoading(
      errorRef,
      async () => {
        const answer = await request()
        if (!vehicleStore.isForAnotherCar(vin)) await apply(answer)
      },
      vehicleStore.whileCarShown(vin),
    )
  }

  return { vehicleStore, loading, forCar }
}
