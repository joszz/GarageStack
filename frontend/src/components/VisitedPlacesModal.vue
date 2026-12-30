<script setup lang="ts">
import '@/assets/listDetail.css'
import '@/assets/visitedPlaces.css'
import { computed, nextTick, ref, useTemplateRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRouter } from 'vue-router'
import { LCircleMarker, LMap } from '@vue-leaflet/vue-leaflet'
import type { PlaceVisit, VisitedPeriod, VisitedPlace } from '@/services/visitedPlacesApi'
import type { ChipOption } from '@/utils/chips'
import { formatDate } from '@/utils/format'
import { DEFAULT_MAP_CENTER, fitToPoints, type LeafletMap } from '@/utils/leaflet'
import {
  formatStay,
  matchesPlaceSearch,
  placeRadius,
  visitedPlaceIcon,
  visitedPlaceName,
} from '@/utils/visitedPlaces'
import { scrollParent } from '@/utils/viewport'
import { useCommutePlacesStore } from '@/stores/commutePlaces'
import { useTripLogStore } from '@/stores/tripLog'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { useBasemap } from '@/composables/useBasemap'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { useLeafletMap } from '@/composables/useLeafletMap'
import { useVisitedPlaces, type VisitedScope } from '@/composables/useVisitedPlaces'
import ChipGroup from './ChipGroup.vue'
import CommutePlacesModal from './CommutePlacesModal.vue'
import DetailModal from './DetailModal.vue'
import VisitedPlaceDetail from './VisitedPlaceDetail.vue'

// Where the car goes: the places on a map and in a list, the most visited first, and behind each
// one its visits. From there a spot can be saved as a place, and a visit opened in the trip log.
const props = defineProps<{
  open: boolean
  vin: string | null
  period: VisitedPeriod
  /** The period in words, for the choice between it and every trip. */
  periodLabel: string
  periodPlaces: readonly VisitedPlace[]
}>()
const emit = defineEmits<{ (e: 'close'): void }>()

const { t } = useI18n()
const router = useRouter()
const tripLog = useTripLogStore()
const commutePlaces = useCommutePlacesStore()
const uiSettings = useUiSettingsStore()
const errorMessage = useErrorMessage()

const { scope, query, places, loading, error, loadAll } = useVisitedPlaces({
  open: () => props.open,
  vin: () => props.vin,
  period: () => props.period,
  periodPlaces: () => props.periodPlaces,
})
const scopes = computed<ChipOption<VisitedScope>[]>(() => [
  { value: 'period', label: props.periodLabel },
  { value: 'all', label: t('visitedPlaces.all') },
])

const search = ref('')
const listed = computed(() =>
  places.value.filter((place) => matchesPlaceSearch(place, search.value.trim(), t)),
)

const pickedTripId = ref<number | null>(null)
const picked = computed(
  () => places.value.find((place) => place.latestTripId === pickedTripId.value) ?? null,
)

watch(
  () => props.open,
  (open) => {
    if (!open) return
    pickedTripId.value = null
    search.value = ''
    // What a spot saved from here starts as goes by the places there are.
    if (props.vin) void commutePlaces.fetchPlaces(props.vin)
  },
)
watch(scope, () => {
  pickedTripId.value = null
})

// A place opens at the top of the dialog, on its map, and going back returns to where the list was.
const mapBox = useTemplateRef<HTMLElement>('mapBox')
let listScroll = 0

function pick(place: VisitedPlace) {
  const dialog = mapBox.value && scrollParent(mapBox.value)
  if (dialog && !picked.value) listScroll = dialog.scrollTop
  pickedTripId.value = place.latestTripId
  if (dialog) dialog.scrollTop = 0
}

async function backToList() {
  pickedTripId.value = null
  await nextTick()
  const dialog = mapBox.value && scrollParent(mapBox.value)
  if (dialog) dialog.scrollTop = listScroll
}

function lineOf(place: VisitedPlace): string {
  const date = formatDate(place.lastVisitAt)
  return place.typicalStayMinutes === null
    ? t('visitedPlaces.last', { date })
    : t('visitedPlaces.lastAndStay', { date, duration: formatStay(place.typicalStayMinutes, t) })
}

// ── Map ───────────────────────────────────────────────────

const { mapInstance, bindMapReady } = useLeafletMap()
useBasemap(mapInstance)

/** The picked place, or all of those listed. */
function frame(map: LeafletMap) {
  const shown = picked.value ? [picked.value] : listed.value
  fitToPoints(
    map,
    shown.map((place): [number, number] => [place.latitude, place.longitude]),
    24,
  )
}
function onMapReady(map: LeafletMap) {
  bindMapReady(map, () => frame(map))
}
// By which places they are: an address coming in moves nothing.
watch(
  () => `${pickedTripId.value}|${listed.value.map((place) => place.latestTripId).join()}`,
  () => {
    if (mapInstance.value) frame(mapInstance.value)
  },
)

// ── From a place onwards ──────────────────────────────────

const saveAt = ref<{ latitude: number; longitude: number } | null>(null)

function openTrip(visit: PlaceVisit) {
  const started = new Date(visit.startedAt)
  uiSettings.tripLogPeriod = { year: started.getFullYear(), month: started.getMonth() }
  tripLog.tripToShow = visit.tripId
  emit('close')
  void router.push({ name: 'tripLog' })
}
</script>

<template>
  <DetailModal
    :open="open"
    :title="t('statistics.insights.parkingLocations')"
    wide
    @close="emit('close')"
  >
    <div ref="mapBox" class="visited-places__map">
      <LMap :zoom="13" :center="DEFAULT_MAP_CENTER" @ready="onMapReady">
        <LCircleMarker
          v-for="place in listed"
          :key="`${place.latestTripId}-${place === picked}`"
          :lat-lng="[place.latitude, place.longitude]"
          :radius="placeRadius(place.visits)"
          :class-name="place === picked ? 'visited-spot visited-spot--picked' : 'visited-spot'"
          :weight="2"
          @click="pick(place)"
        />
      </LMap>
    </div>

    <VisitedPlaceDetail
      v-if="picked && vin"
      :vin="vin"
      :place="picked"
      :period="query"
      @back="backToList"
      @save="saveAt = { latitude: picked.latitude, longitude: picked.longitude }"
      @open-trip="openTrip"
    />
    <template v-else>
      <div class="visited-places__filters">
        <ChipGroup v-model="scope" :options="scopes" :group-label="t('visitedPlaces.scope')" />
        <input
          v-model="search"
          type="search"
          class="form-control visited-places__search"
          :placeholder="t('visitedPlaces.search')"
          :aria-label="t('visitedPlaces.search')"
        />
      </div>

      <p v-if="error && scope === 'all'" class="text-sm text-danger" role="alert">
        {{ errorMessage(error) }}
        <button type="button" class="btn btn-outline-secondary btn-sm" @click="loadAll">
          {{ t('common.retry') }}
        </button>
      </p>
      <p v-else-if="loading && places.length === 0" class="text-sm text-muted" aria-live="polite">
        {{ t('common.loading') }}
      </p>
      <p v-else-if="listed.length === 0" class="text-sm text-muted">
        {{ search.trim() ? t('visitedPlaces.searchEmpty') : t('visitedPlaces.empty') }}
      </p>
      <ul v-else class="visited-list">
        <li v-for="place in listed" :key="place.latestTripId">
          <button type="button" class="visited-row" @click="pick(place)">
            <span class="visited-row__name"
              ><font-awesome-icon
                :icon="visitedPlaceIcon(place)"
                :class="{ 'visited-row__saved': place.saved }"
                aria-hidden="true"
              />{{ visitedPlaceName(place, t) }}</span
            >
            <span class="visited-row__line text-sm text-muted">{{ lineOf(place) }}</span>
            <span class="visited-row__value">{{ t('visitedPlaces.visits', place.visits) }}</span>
            <font-awesome-icon
              icon="chevron-right"
              class="visited-row__chevron text-muted"
              aria-hidden="true"
            />
          </button>
        </li>
      </ul>
    </template>
  </DetailModal>

  <CommutePlacesModal
    :open="saveAt !== null"
    :vin="vin"
    :pick="saveAt"
    :fallback-center="null"
    @close="saveAt = null"
  />
</template>
