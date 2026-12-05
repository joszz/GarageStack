import { defineStore } from 'pinia'
import { ref, shallowRef, watch } from 'vue'
import { useLoadingTracker } from '@/composables/useLoadingTracker'
import { useVehicleStore } from '@/stores/vehicle'
import {
  favouriteRoutesApi,
  type FavouriteRoute,
  type FavouriteRouteInput,
  type FavouriteRouteRuns,
} from '@/services/favouriteRoutesApi'

export const useFavouriteRoutesStore = defineStore('favouriteRoutes', () => {
  const routes = ref<FavouriteRoute[]>([])
  /** Whether the list has been asked for the car shown, so a page can tell "none" from "not yet". */
  const loaded = ref(false)
  const { loading, withLoading } = useLoadingTracker()
  const loadError = ref<Error | null>(null)
  const actionError = ref<Error | null>(null)

  // The runs of each route asked for, by its id: opening a route again shows them at once. A run
  // list holds the trip log entries themselves, which are only ever replaced, never changed.
  const runs = shallowRef(new Map<number, FavouriteRouteRuns>())
  const { loading: runsLoading, withLoading: withRunsLoading } = useLoadingTracker()
  const runsError = ref<Error | null>(null)

  // The routes belong to one car: dropped when the user picks another, and an answer for the car
  // switched away from (a slow one, still on its way) is not kept.
  const vehicleStore = useVehicleStore()
  watch(
    () => vehicleStore.switchCount,
    () => {
      routes.value = []
      loaded.value = false
      runs.value = new Map()
    },
  )

  function forgetRuns(id: number) {
    const next = new Map(runs.value)
    next.delete(id)
    runs.value = next
  }

  async function fetchRoutes(vin: string) {
    await withLoading(
      loadError,
      async () => {
        const list = await favouriteRoutesApi.list(vin)
        if (vehicleStore.isForAnotherCar(vin)) return
        routes.value = list
        loaded.value = true
      },
      vehicleStore.whileCarShown(vin),
    )
  }

  async function fetchRuns(vin: string, id: number) {
    await withRunsLoading(
      runsError,
      async () => {
        const answer = await favouriteRoutesApi.runs(vin, id)
        if (vehicleStore.isForAnotherCar(vin)) return
        runs.value = new Map(runs.value).set(id, answer)
      },
      vehicleStore.whileCarShown(vin),
    )
  }

  /**
   * Saves a new route, or changes the one with `id`. Resolves to the route as saved, or null with
   * `actionError` set when it failed. Its runs are asked for again, as a moved end changes them.
   */
  async function saveRoute(
    vin: string,
    input: FavouriteRouteInput,
    id?: number,
  ): Promise<FavouriteRoute | null> {
    let saved: FavouriteRoute | null = null
    await withLoading(
      actionError,
      async () => {
        const route =
          id === undefined
            ? await favouriteRoutesApi.create(vin, input)
            : await favouriteRoutesApi.update(vin, id, input)
        saved = route
        if (vehicleStore.isForAnotherCar(vin)) return
        forgetRuns(route.id)
        const at = routes.value.findIndex((r) => r.id === route.id)
        routes.value =
          at < 0
            ? [...routes.value, route]
            : routes.value.map((r) => (r.id === route.id ? route : r))
      },
      vehicleStore.whileCarShown(vin),
    )
    return saved
  }

  /** Removes a route; its runs stay in the trip log. Resolves to whether it went through. */
  async function removeRoute(vin: string, id: number): Promise<boolean> {
    let removed = false
    await withLoading(
      actionError,
      async () => {
        await favouriteRoutesApi.remove(vin, id)
        removed = true
        if (vehicleStore.isForAnotherCar(vin)) return
        routes.value = routes.value.filter((r) => r.id !== id)
        forgetRuns(id)
      },
      vehicleStore.whileCarShown(vin),
    )
    return removed
  }

  return {
    routes,
    loaded,
    loading,
    loadError,
    actionError,
    runs,
    runsLoading,
    runsError,
    fetchRoutes,
    fetchRuns,
    saveRoute,
    removeRoute,
  }
})
