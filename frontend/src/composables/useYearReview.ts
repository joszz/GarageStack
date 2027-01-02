import { computed, ref, watch, type Ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { useVehicleStore } from '@/stores/vehicle'
import { useCommutePlacesStore } from '@/stores/commutePlaces'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { tripLogApi, type TripLogEntry } from '@/services/tripLogApi'
import { vehicleApi, type DailyStat } from '@/services/vehicleApi'
import { browserTimeZone, localDateKey } from '@/utils/dates'
import { burnsFuel, plugsIn } from '@/utils/vehicleType'
import { energyUnit } from '@/utils/energy'
import { newestRequest } from '@/utils/newestRequest'
import { cityName } from '@/utils/places'
import { commutePlaceAt, commutePlaceName } from '@/utils/commutePlaces'
import { drivenInTheSouth, reviewYear, seasonEfficiencies, yearBounds } from '@/utils/yearReview'

/**
 * A year of the active car's trips and daily counters, summed up for the year in review: the
 * trip log for the numbers and the places, the daily statistics for what each season used. Asked
 * again when the year or the car changes; an answer for a year or car left meanwhile is dropped.
 */
export function useYearReview(year: Ref<number>) {
  const { t } = useI18n()
  const vehicleStore = useVehicleStore()
  const placesStore = useCommutePlacesStore()
  const errorMessage = useErrorMessage()

  const entries = ref<TripLogEntry[]>([])
  const days = ref<DailyStat[]>([])
  const loading = ref(false)
  const error = ref<string | null>(null)

  // A load overtaken by another year or car leaves the page to the newer one: its
  // answer, its failure and, as it finishes, the word that the page has loaded.
  const requests = newestRequest()

  async function load() {
    const isNewest = requests.start()
    const vin = vehicleStore.activeVin
    const asked = year.value
    entries.value = []
    days.value = []
    error.value = null
    loading.value = true
    if (!vin) {
      // Opened by its address, so no other page has asked for the cars yet. The one that comes in
      // loads its year (the watch below).
      await vehicleStore.fetchVehicles()
      if (isNewest() && !vehicleStore.activeVin) {
        // The store keeps its failure rather than throwing it. Without it, a year that could not be
        // asked for would read as a year without trips.
        error.value = errorMessage(vehicleStore.vehiclesError)
        loading.value = false
      }
      return
    }
    try {
      const { from, to } = yearBounds(asked)
      // The daily rows stop at today: the API has none for days still to come.
      const today = new Date()
      const lastDay = to.getTime() > today.getTime() ? today : new Date(asked, 11, 31)
      const [log, stats] = await Promise.all([
        tripLogApi.log(vin, from.toISOString(), to.toISOString()),
        vehicleApi.dailyStats(vin, localDateKey(from), localDateKey(lastDay), browserTimeZone()),
        placesStore.fetchPlaces(vin),
      ])
      if (!isNewest()) return
      entries.value = log
      days.value = stats
    } catch (e) {
      if (isNewest()) error.value = errorMessage(e)
    } finally {
      if (isNewest()) loading.value = false
    }
  }

  watch([year, () => vehicleStore.activeVin], load, { immediate: true })

  // A saved place by its name, anywhere else by its town.
  function destinationOf(entry: TripLogEntry): string | null {
    const place = commutePlaceAt(placesStore.places, entry.endLatitude, entry.endLongitude)
    return place ? commutePlaceName(place, t) : cityName(entry.endPlace)
  }

  const review = computed(() => reviewYear(entries.value, year.value, destinationOf))

  const seasons = computed(() => {
    const type = vehicleStore.effectiveVehicleType
    if (!burnsFuel(type) && !plugsIn(type)) return []
    return seasonEfficiencies(
      days.value,
      vehicleStore.energyCounterScale,
      energyUnit(type),
      drivenInTheSouth(entries.value),
    )
  })

  return { review, seasons, loading, error, reload: load }
}
