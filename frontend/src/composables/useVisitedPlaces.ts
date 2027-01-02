import { computed, onUnmounted, ref, shallowRef, watch } from 'vue'
import { GEOCODE_MAX_ATTEMPTS, GEOCODE_RETRY_DELAY_MS, type Place } from '@/services/mapApi'
import { MAX_TRIPS_PER_PLACES_REQUEST, tripLogApi } from '@/services/tripLogApi'
import {
  visitedPlacesApi,
  type VisitedPeriod,
  type VisitedPlace,
} from '@/services/visitedPlacesApi'
import { useCommutePlacesStore } from '@/stores/commutePlaces'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { asError } from '@/utils/errors'
import { localeLanguage } from '@/utils/locale'
import { newestRequest } from '@/utils/newestRequest'
import { resolveInRounds } from '@/utils/resolveInRounds'

export type VisitedScope = 'period' | 'all'

/**
 * The places the dialog lists: those of the period, which the page around it has, or those of every
 * trip, asked for once someone wants them. While the dialog is open, addresses nobody looked up yet
 * are, by one trip per place; the server keeps them with the trip.
 */
export function useVisitedPlaces(source: {
  open: () => boolean
  vin: () => string | null
  period: () => VisitedPeriod
  periodPlaces: () => readonly VisitedPlace[]
}) {
  const settings = useUiSettingsStore()
  const commutePlaces = useCommutePlacesStore()

  const scope = ref<VisitedScope>('period')
  const allPlaces = shallowRef<readonly VisitedPlace[] | null>(null)
  const loading = ref(false)
  const error = ref<Error | null>(null)
  /** Addresses found while the dialog is open, by the trip they were asked with. */
  const found = shallowRef<ReadonlyMap<number, Place>>(new Map())

  const query = computed<VisitedPeriod>(() => (scope.value === 'all' ? {} : source.period()))
  const places = computed(() =>
    (scope.value === 'all' ? (allPlaces.value ?? []) : source.periodPlaces()).map((place) =>
      place.address ? place : { ...place, address: found.value.get(place.latestTripId) ?? null },
    ),
  )

  // An answer for a car or a set of places left meanwhile is dropped.
  const requests = newestRequest()

  async function loadAll() {
    const vin = source.vin()
    if (!vin) return
    const isNewest = requests.start()
    loading.value = true
    error.value = null
    try {
      const list = await visitedPlacesApi.list(vin, {})
      if (isNewest()) allPlaces.value = list
    } catch (e) {
      if (isNewest()) error.value = asError(e)
    } finally {
      if (isNewest()) loading.value = false
    }
  }

  watch(scope, (now) => {
    if (now === 'all' && !allPlaces.value) void loadAll()
  })
  // The page asks for the period's places again itself.
  watch(
    () => commutePlaces.revision,
    () => {
      if (scope.value === 'all') void loadAll()
      else allPlaces.value = null
    },
  )
  watch(source.vin, () => {
    requests.drop()
    scope.value = 'period'
    allPlaces.value = null
    loading.value = false
    error.value = null
  })
  // Trips saved since are not in a list from the last time it was open.
  watch(source.open, (open) => {
    if (!open) return
    scope.value = 'period'
    allPlaces.value = null
  })

  // ── Addresses still missing ───────────────────────────────

  let looking = false
  let gone = false
  const attempts = new Map<number, number>()

  async function lookUpAddresses() {
    const vin = source.vin()
    if (!vin || looking) return
    looking = true
    const wanted = () =>
      places.value.filter(
        (place) =>
          !place.saved &&
          !place.address &&
          (attempts.get(place.latestTripId) ?? 0) < GEOCODE_MAX_ATTEMPTS,
      )
    try {
      await resolveInRounds<VisitedPlace>(
        {
          active: () =>
            !gone && source.open() && source.vin() === vin && settings.placeNamesEnabled,
          nextBatch: () => wanted().slice(0, MAX_TRIPS_PER_PLACES_REQUEST),
          ask: async (batch) => {
            const answer = await tripLogApi.resolvePlaces(
              vin,
              batch.map((place) => place.latestTripId),
              localeLanguage(settings.locale),
            )
            if (!answer.available) return null
            const next = new Map(found.value)
            for (const { id, endPlace } of answer.trips) if (endPlace) next.set(id, endPlace)
            found.value = next
            return batch.filter((place) => !next.has(place.latestTripId))
          },
          countAttempt: ({ latestTripId }) =>
            attempts.set(latestTripId, (attempts.get(latestTripId) ?? 0) + 1),
          hasMore: () => wanted().length > 0,
          onEnd: () => {
            looking = false
          },
        },
        GEOCODE_RETRY_DELAY_MS,
      )
    } catch {
      // The list reads as coordinates where an address is missing.
    }
  }

  watch([source.open, places], ([open]) => {
    if (open) void lookUpAddresses()
  })
  onUnmounted(() => {
    gone = true
    requests.drop()
  })

  return { scope, query, places, loading, error, loadAll }
}
