<script setup lang="ts">
import { onMounted, computed, ref, watch, nextTick, useTemplateRef } from 'vue'
import { storeToRefs } from 'pinia'
import { useI18n } from 'vue-i18n'
import { useRoute, useRouter } from 'vue-router'
import { useVehicleStore } from '@/stores/vehicle'
import { useMapSettingsStore } from '@/stores/settingsMap'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { useFavouriteRoutesStore } from '@/stores/favouriteRoutes'
import { LMap, LMarker, LPopup } from '@vue-leaflet/vue-leaflet'
import MapFilterPanel from '@/components/map/MapFilterPanel.vue'
import MapLayerPanel from '@/components/map/MapLayerPanel.vue'
import TripSidebar from '@/components/map/TripSidebar.vue'
import SpeedLegend from '@/components/map/SpeedLegend.vue'
import MapLegend from '@/components/MapLegend.vue'
import MapLegendSection from '@/components/MapLegendSection.vue'
import PhoneSourceKey from '@/components/PhoneSourceKey.vue'
import SpeedLimitLegend from '@/components/map/SpeedLimitLegend.vue'
import LocationDirections from '@/components/LocationDirections.vue'
import { useInfiniteScroll } from '@/composables/useInfiniteScroll'
import { usePoiLayers } from '@/composables/usePoiLayers'
import { useLeafletMap } from '@/composables/useLeafletMap'
import { useBasemap } from '@/composables/useBasemap'
import { useReverseGeocode } from '@/composables/useReverseGeocode'
import { useTripMatch } from '@/composables/useTripMatch'
import { useTripLayers } from '@/composables/useTripLayers'
import { addressLabel, cityName } from '@/utils/places'
import { carLocation } from '@/utils/carLocation'
import { buildTripRow } from '@/utils/tripRows'
import { distanceWeightedSamples } from '@/utils/heatSamples'
import type { GeoPoint } from '@/services/mapApi'
import { vehicleName } from '@/utils/vehicleLabels'
import { DEFAULT_MAP_CENTER, type LeafletMap } from '@/utils/leaflet'
import '@/assets/map.css'
import '@/assets/tripLines.css'
import '@/assets/tripMarkers.css'
import type { Trip } from '@/services/vehicleApi'
import { speedLimitSummary } from '@/utils/speedLimits'
import { startOfLocalDay } from '@/utils/dates'
import {
  formatPeriodRange,
  MAP_PERIOD,
  periodIncludes,
  periodQuery,
  resolvePeriod,
} from '@/utils/period'
import { DAY_MONTH, formatDate } from '@/utils/format'
import { isPhoneViewport } from '@/utils/viewport'
import { useUnits } from '@/composables/useUnits'
import { useReconnect } from '@/composables/useReconnect'
import { useConnection } from '@/composables/useConnection'
import { burnsFuel, plugsIn } from '@/utils/vehicleType'
import { latLngsOf } from '@/utils/geo'
import { hasPhonePoints, withoutPhonePoints } from '@/utils/tripSources'
import { endsOfPoints, isRunOf } from '@/utils/favouriteRoutes'
import ViewHeader from '@/components/ViewHeader.vue'

const { t } = useI18n()
const units = useUnits()
const route = useRoute()
const router = useRouter()
const store = useVehicleStore()
// Editing a route needs the server: the button is not offered without it.
const connection = useConnection()
const settingsStore = useMapSettingsStore()
const uiSettingsStore = useUiSettingsStore()
const favouriteRoutes = useFavouriteRoutesStore()

const vin = computed(() => store.activeVin)
const status = computed(() => store.currentStatus)
const location = computed(() => carLocation(store.activeVehicle, status.value))
// Phone GPS is a layer: off, the map draws every trip as the car recorded it, without the points
// a phone (Dawarich or the installed app) added. The sidebar keeps the trips as saved. Offered
// only once a phone added something to one of them.
// The period's trips, or only the runs of the favourite route chosen under Filters. Everything
// below reads this list, so a trip's index means the same in the sidebar, the lines and the heatmap.
// A saved route id the car has no route for draws every trip.
const { mapRouteId } = storeToRefs(uiSettingsStore)
const mapRoute = computed(
  () => favouriteRoutes.routes.find((r) => r.id === mapRouteId.value) ?? null,
)
const shownTrips = computed(() => {
  const chosen = mapRoute.value
  if (!chosen) return store.trips
  return store.trips.filter((trip) => {
    const ends = endsOfPoints(trip.points)
    return ends !== null && isRunOf(chosen, ends)
  })
})
const phoneGpsAvailable = computed(() => shownTrips.value.some(hasPhonePoints))
const trips = computed(() =>
  settingsStore.phoneGpsEnabled ? shownTrips.value : shownTrips.value.map(withoutPhonePoints),
)
const vehicleType = computed(() => store.effectiveVehicleType)
// Which of the two cars' rows either panel offers. Until vehicleType resolves from 'unknown',
// neither flag is true, so both cars' layer rows and both their filters would appear and then
// half of them be taken away again once the type is known - a visible shift in either panel.
// Staying false while unknown keeps each panel from ever showing more rows than its final,
// resolved state. The badges count off the same two, so a setting left over from another car
// never gets counted against a row this one has no way to reach.
const carTakesFuel = computed(() => burnsFuel(vehicleType.value))
const carTakesCharge = computed(() => plugsIn(vehicleType.value))
const selectedTripIndex = ref<number | null>(null)
const { speedOverlayEnabled, speedLimitOverlayEnabled } = storeToRefs(settingsStore)
const { mapPeriod } = storeToRefs(uiSettingsStore)
const period = computed(() => resolvePeriod(mapPeriod.value, new Date(), MAP_PERIOD.maxDays))
const periodLabel = computed(() => formatPeriodRange(period.value))

let shouldSelectLatest = route.query.selectLatest === '1'

// A trip opened from the trip log, selected once the trips have loaded. One from before the
// period is shown with the rest of its day instead, as the map cannot load years of fixes at
// once, until the period is asked for again.
let pendingTripId = Number(route.query.trip) || null
const shownDay = ref<{ from: string; to: string } | null>(dayOf(route.query.at))

function dayOf(at: unknown): { from: string; to: string } | null {
  if (pendingTripId === null || typeof at !== 'string') return null
  const startedAt = new Date(at)
  if (Number.isNaN(startedAt.getTime())) return null
  if (periodIncludes(period.value, startedAt)) return null
  const from = startOfLocalDay(startedAt)
  const to = new Date(from.getFullYear(), from.getMonth(), from.getDate() + 1)
  return { from: from.toISOString(), to: new Date(Math.min(+to, Date.now())).toISOString() }
}

const shownDayLabel = computed(() =>
  shownDay.value
    ? formatDate(shownDay.value.from, { weekday: 'short', ...DAY_MONTH, year: 'numeric' })
    : null,
)

function fetchShownTrips(v: string) {
  const day = shownDay.value
  if (day) return store.fetchTrips(v, day.from, day.to)
  const { fromIso, toIso } = periodQuery(period.value)
  return store.fetchTrips(v, fromIso, toIso)
}
const LOAD_MORE_SIZE = 10

// How many samples the heatmap is drawn from. It renders to a canvas rather than one DOM element
// per point, so it tolerates far more than the polyline overlay, but a 90-day range still has to
// stay quick to rebuild. The spacing between samples follows from this budget and how far the
// trips run in total, so a longer period draws coarser instead of slower.
const MAX_HEATMAP_POINTS = 5000

const mapWrapperRef = ref<HTMLElement | null>(null)
const sidebar = useTemplateRef<InstanceType<typeof TripSidebar>>('sidebar')
const carPopup = useTemplateRef<InstanceType<typeof LPopup>>('carPopup')
const directionsOpen = ref(false)
const { mapInstance, bindMapReady } = useLeafletMap(mapWrapperRef)

// Vector basemap in the tile pane: follows the theme and the UI language, and everything below
// draws on top of it exactly as it did over the raster tiles.
useBasemap(mapInstance)

// Charging-station / fuel-station / service-area layers: settings bindings, on-demand tile
// fetching/caching, marker clustering, and popups all live in this composable so this view only
// has to wire up the returned bindings and trigger the initial load once the map is ready.
const { speedCamerasAvailable, availableFuelBrands, brandsLoading, poiLoading, loadLayers } =
  usePoiLayers({ mapInstance, vehicleType })

// Static initial centre - controlled by fitAll/flyToStatus after data loads.
const center = DEFAULT_MAP_CENTER

// Trips displayed newest-first in the sidebar; selectedTripIndex is always the real shownTrips index.
const newestFirstTrips = computed(() => [...shownTrips.value].reverse())

const {
  displayItems: displayTrips,
  reset: resetTripScroll,
  showAtLeast: showTripsAtLeast,
  observe: observeTrips,
} = useInfiniteScroll(newestFirstTrips, LOAD_MORE_SIZE)

function realIndex(newestFirstIdx: number): number {
  return shownTrips.value.length - 1 - newestFirstIdx
}

// The backend always appends the still-open segment as the last trip while the car hasn't
// been parked for 5+ minutes, so a positive currentJourneyDistance means that last trip is
// the one currently being driven. Narrowed to a route, it is only listed if it runs it so far,
// and then not necessarily last.
const activeTripIndex = computed<number | null>(() => {
  const dist = status.value?.currentJourneyDistance
  if (dist == null || dist <= 0) return null
  const driving = store.trips[store.trips.length - 1]
  const idx = driving ? shownTrips.value.indexOf(driving) : -1
  return idx === -1 ? null : idx
})

const activeCarLatLng = computed<[number, number] | null>(() => {
  const s = status.value
  if (s?.latitude != null && s?.longitude != null) return [s.latitude, s.longitude]
  const idx = activeTripIndex.value
  const trip = idx !== null ? trips.value[idx] : undefined
  const last = trip?.points[trip.points.length - 1]
  return last ? [last.latitude, last.longitude] : null
})

// ── Snapped trip lines ─────────────────────────────────────────────────────────
// Only the selected trip is snapped: it is the one drawn as a line rather than as part of the
// heatmap, and matching every trip in a 90-day range would be hundreds of requests for lines
// nobody is looking at closely.
const { requestMatch, matchFor, snapEnabled, matching: tripMatching } = useTripMatch()

const selectedTrip = computed<Trip | null>(() =>
  selectedTripIndex.value === null ? null : (trips.value[selectedTripIndex.value] ?? null),
)
const selectedMatch = computed(() => matchFor(selectedTrip.value))

/**
 * What the map says about snapping right now: that it is waiting for the matcher, or how long the
 * trip turned out to be once its fixes were put on the roads. Null while no trip is selected, or
 * when the matcher had nothing to add, so the map stays quiet about a line that is simply raw.
 */
const snapStatus = computed<{ snapping: boolean; km: number } | null>(() => {
  if (selectedTripIndex.value === null || !snapEnabled.value) return null
  const match = selectedMatch.value
  if (match) return { snapping: false, km: match.matchedKm }
  return tripMatching.value ? { snapping: true, km: 0 } : null
})

watch(
  [selectedTrip, snapEnabled],
  ([trip, enabled]) => {
    if (enabled) requestMatch(trip)
  },
  { immediate: true },
)

// ── Heatmap points ─────────────────────────────────────────────────────────────
/**
 * The lines the heat is sampled along: a trip's snapped line where one is already cached, its raw
 * fixes otherwise. Nothing extra is requested for this, so the heat follows the roads for trips
 * that have been selected at some point and cuts corners like the raw fixes do for the rest.
 */
const heatLines = computed<[number, number][][]>(() =>
  trips.value.map((trip) => matchFor(trip)?.coordinates ?? latLngsOf(trip.points)),
)

const heatPoints = computed(() => distanceWeightedSamples(heatLines.value, MAX_HEATMAP_POINTS))

// ── Speed limits ───────────────────────────────────────────────────────────────
// The limits come with the snapped line: they belong to the roads the matcher found, so there is
// nothing to show until a trip is selected and matched.
const speedLimitSummaryOfTrip = computed(() => {
  if (!speedLimitOverlayEnabled.value) return null
  const match = selectedMatch.value
  return match ? speedLimitSummary(match) : null
})

/**
 * Whether the line is drawn in limit colours. A trip whose roads OSM holds no limit for anywhere
 * would come out uniformly grey, which says less than the trip's own colour does, so it keeps
 * that and the legend says why.
 */
const limitColoursShown = computed(
  () => (speedLimitSummaryOfTrip.value?.knownKm ?? 0) > 0 && selectedMatch.value !== null,
)

// Points a phone logged (Dawarich or the app) are drawn dotted, which the legend explains. With
// the layer off the selected trip has none, so the key goes with them.
const tripHasPhonePoints = computed(() =>
  selectedTrip.value ? hasPhonePoints(selectedTrip.value) : false,
)

// Every key the map shows sits in one legend behind one button. A phone's map is too short to
// give it its room by default, so there it starts folded to its button. Once opened or folded,
// the legend stays that way on this device.
const legendExpanded = computed({
  get: () => settingsStore.legendExpanded ?? !isPhoneViewport(),
  set: (expanded: boolean) => {
    settingsStore.legendExpanded = expanded
  },
})

// Above the map, the trip list folds to its title to give the map its height. Open until it is
// folded, and then it stays that way on this device.
const tripListExpanded = computed({
  get: () => settingsStore.tripListExpanded ?? true,
  set: (expanded: boolean) => {
    settingsStore.tripListExpanded = expanded
  },
})

// ── Drawing ────────────────────────────────────────────────────────────────────
const tripLayers = useTripLayers({
  map: mapInstance,
  trips,
  selectedIndex: selectedTripIndex,
  activeIndex: activeTripIndex,
  status,
  activeCarLatLng,
  selectedMatch,
  limitColoursShown,
  heatPoints,
  onSelect: selectTrip,
  takePendingSelection: () => {
    const latest = shouldSelectLatest
    const id = pendingTripId
    shouldSelectLatest = false
    pendingTripId = null
    if (latest) return shownTrips.value.length - 1
    const idx = id === null ? -1 : shownTrips.value.findIndex((trip) => trip.id === id)
    return idx === -1 ? null : idx
  },
})

// ── Place names ────────────────────────────────────────────────────────────────
const { requestPlaces, placeFor, placeNamesEnabled, placesResolving } = useReverseGeocode()

function tripEnds(trip: Trip) {
  return { start: trip.points[0], end: trip.points[trip.points.length - 1] }
}

// Only the rows the sidebar actually shows are looked up: a 90-day range would otherwise queue
// hundreds of lookups for trips nobody has scrolled to. The list grows, so this grows with it.
// The trip being driven contributes only its origin, because its last point is the car's live
// position: asking about that as it moves would be a lookup every few hundred metres.
const visibleTripEnds = computed<GeoPoint[]>(() =>
  displayTrips.value.flatMap((trip, displayIdx) => {
    const { start, end } = tripEnds(trip)
    const wanted = realIndex(displayIdx) === activeTripIndex.value ? [start] : [start, end]
    return wanted
      .filter((p): p is NonNullable<typeof p> => p != null)
      .map((p) => ({ lat: p.latitude, lng: p.longitude }))
  }),
)

watch(visibleTripEnds, (points) => requestPlaces(points, 'city'), { immediate: true })

// The car's own street and city, for its popup. Only while parked: on the move this would ask
// for a new address on every position update, and name a street the car has already left.
const parkedCarLatLng = computed<GeoPoint | null>(() => {
  const point = location.value
  if (!point || point.mayBeMoving || activeTripIndex.value !== null) return null
  return { lat: point.latitude, lng: point.longitude }
})

watch(
  parkedCarLatLng,
  (point) => {
    if (point) requestPlaces([point], 'address')
  },
  { immediate: true },
)

const carAddress = computed(() =>
  addressLabel(placeFor(parkedCarLatLng.value?.lat, parkedCarLatLng.value?.lng, 'address')),
)
const carLabel = computed(() => (store.activeVehicle ? vehicleName(store.activeVehicle) : null))

// Leaflet must remeasure the rendered content before it can auto-pan an open popup.
watch(
  [carAddress, carLabel, () => t('directions.open')],
  () => carPopup.value?.leafletObject?.update(),
  { flush: 'post' },
)

// One row model per visible trip, paired with the store index selection works on.
const displayRows = computed(() =>
  displayTrips.value.map((trip, displayIdx) => {
    const { start, end } = tripEnds(trip)
    const realIdx = realIndex(displayIdx)
    return {
      realIdx,
      row: buildTripRow(trip, {
        fromCity: cityName(placeFor(start?.latitude, start?.longitude, 'city')),
        toCity: cityName(placeFor(end?.latitude, end?.longitude, 'city')),
        inProgress: realIdx === activeTripIndex.value,
        canResolve: start != null && end != null && placeNamesEnabled.value,
        resolving: placesResolving.value,
        t,
        units: units.value,
      }),
    }
  }),
)

function flyToStatus() {
  const point = location.value
  if (point) tripLayers.showCar([point.latitude, point.longitude])
}

function onMapReady(map: LeafletMap) {
  // POI layer reload on pan/zoom is handled internally by usePoiLayers (it watches mapInstance).
  bindMapReady(map, () => {
    tripLayers.drawInitial()
    loadLayers(100)
  })
}

// Date range change, or back to it from a single day: reload trips and reset state
async function showPeriod() {
  shownDay.value = null
  resetTripScroll()
  selectedTripIndex.value = null
  if (vin.value) await fetchShownTrips(vin.value)
}

watch(() => `${period.value.first.getTime()}-${period.value.last.getTime()}`, showPeriod)

// Another route lists other trips: the indexes picked before point at other ones now.
watch(mapRoute, () => {
  resetTripScroll()
  selectedTripIndex.value = null
})

// The car's routes, for the filter and to pick the chosen one's runs.
watch(
  vin,
  (v) => {
    if (v) void favouriteRoutes.fetchRoutes(v)
  },
  { immediate: true },
)

// Back from offline: the server's car and trips replace the saved ones, keeping the selection.
useReconnect(async () => {
  if (vin.value) await Promise.all([store.fetchStatus(vin.value), fetchShownTrips(vin.value)])
})

// Trip just finished: silently prepend without resetting selection or page. A day shown from
// the trip log, or a period that ended before today, is in the past, so a new trip is not one
// of its own.
watch(
  () => store.tripJustCompleted,
  async (completed) => {
    if (!completed || !vin.value || shownDay.value) return
    const { fromIso, toIso } = periodQuery(period.value)
    if (toIso) return
    await store.fetchTrips(vin.value, fromIso)
  },
)

function selectTrip(realIdx: number) {
  selectedTripIndex.value = selectedTripIndex.value === realIdx ? null : realIdx
}

// A trip selected on the map, or opened from the trip log, may be further down the list than it
// has grown yet; its row is shown, so the sidebar can bring it into view.
watch(selectedTripIndex, (idx) => {
  if (idx !== null) showTripsAtLeast(shownTrips.value.length - idx)
})

onMounted(async () => {
  // A trip opened from the trip log, or the newest one from the dashboard, is shown whatever route
  // the map was narrowed to.
  if (route.query.trip || route.query.selectLatest) mapRouteId.value = null
  if (route.query.selectLatest || route.query.trip) {
    router.replace({ name: 'map' })
  }
  await store.fetchVehicles()
  if (vin.value) {
    await Promise.all([
      store.fetchStatus(vin.value),
      store.fetchConfig(vin.value),
      fetchShownTrips(vin.value),
    ])
  }
  nextTick(() => {
    observeTrips(sidebar.value?.root ?? null, sidebar.value?.sentinel ?? null)
  })
})
</script>

<template>
  <div class="view-container view-container--map">
    <ViewHeader :title="t('nav.map')" :caption="periodLabel" :subtitle="t('trips.subtitle')">
      <template #actions>
        <!-- Filters narrow what the map draws; the layer button on the map decides what it draws
             at all. -->
        <MapFilterPanel
          :car-takes-fuel="carTakesFuel"
          :car-takes-charge="carTakesCharge"
          :fuel-brands="availableFuelBrands"
          :brands-loading="brandsLoading"
          :routes="favouriteRoutes.routes"
        />
      </template>
    </ViewHeader>

    <div class="map-layout">
      <TripSidebar
        ref="sidebar"
        v-model:expanded="tripListExpanded"
        :rows="displayRows"
        :loading="store.loading"
        :empty="!shownTrips.length"
        :selected-index="selectedTripIndex"
        :active-index="activeTripIndex"
        :skeleton-rows="LOAD_MORE_SIZE"
        :shown-day="shownDayLabel"
        @select="selectTrip"
        @show-period="showPeriod"
      />

      <!-- Map -->
      <div ref="mapWrapperRef" class="map-wrapper">
        <LMap :zoom="13" :center="center" class="map-canvas" @ready="onMapReady">
          <!-- Current position marker: hidden while a trip is selected -->
          <LMarker
            v-if="location && selectedTripIndex === null"
            :lat-lng="[location.latitude, location.longitude]"
            :options="{ title: carLabel ?? undefined, alt: carLabel ?? '' }"
          >
            <LPopup ref="carPopup" :options="{ className: 'car-popup' }">
              <strong class="car-popup__title">{{ carLabel }}</strong>
              <span v-if="carAddress" class="car-popup__address">{{ carAddress }}</span>
              <button
                type="button"
                class="btn btn-primary btn-sm car-popup__directions"
                aria-haspopup="dialog"
                @click="directionsOpen = true"
              >
                <font-awesome-icon icon="diamond-turn-right" aria-hidden="true" />
                {{ t('directions.open') }}
              </button>
            </LPopup>
          </LMarker>
        </LMap>

        <div class="map-controls-end">
          <button
            type="button"
            class="map-control-btn"
            :disabled="!location"
            :title="t('trips.findCar')"
            :aria-label="t('trips.findCar')"
            @click="flyToStatus"
          >
            <font-awesome-icon icon="location-dot" />
          </button>
          <MapLayerPanel
            :car-takes-fuel="carTakesFuel"
            :car-takes-charge="carTakesCharge"
            :speed-cameras-available="speedCamerasAvailable"
            :phone-gps-available="phoneGpsAvailable"
          />
        </div>

        <div v-if="poiLoading || snapStatus" class="map-pill-stack">
          <div v-if="poiLoading" class="map-pill" role="status" :aria-label="t('trips.poiLoading')">
            <font-awesome-icon icon="spinner" spin aria-hidden="true" />
            {{ t('trips.poiLoading') }}
          </div>
          <div v-if="snapStatus" class="map-pill" role="status">
            <font-awesome-icon v-if="snapStatus.snapping" icon="spinner" spin aria-hidden="true" />
            <font-awesome-icon v-else icon="road-circle-check" />
            {{
              snapStatus.snapping
                ? t('trips.snapping')
                : t('trips.snapped', { distance: units.format('distance', snapStatus.km) })
            }}
          </div>
        </div>

        <div v-if="selectedTrip" class="map-tools">
          <RouterLink
            v-if="selectedTrip.id != null && connection.reachable"
            class="map-control-btn"
            :to="{ name: 'tripEdit', params: { id: selectedTrip.id } }"
            :title="t('trips.editRoute')"
            :aria-label="t('trips.editRoute')"
          >
            <font-awesome-icon icon="pen-to-square" />
          </RouterLink>

          <MapLegend
            v-if="speedOverlayEnabled || tripHasPhonePoints || speedLimitSummaryOfTrip"
            v-model:expanded="legendExpanded"
          >
            <SpeedLegend v-if="speedOverlayEnabled" />
            <MapLegendSection v-if="tripHasPhonePoints" :label="t('dawarich.phonePoints')">
              <PhoneSourceKey />
            </MapLegendSection>
            <SpeedLimitLegend
              v-if="speedLimitSummaryOfTrip"
              :summary="speedLimitSummaryOfTrip"
              :coloured="limitColoursShown"
            />
          </MapLegend>
        </div>
      </div>
    </div>
  </div>
  <LocationDirections :location="location" :open="directionsOpen" @close="directionsOpen = false" />
</template>
