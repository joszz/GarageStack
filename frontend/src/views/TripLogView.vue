<script setup lang="ts">
import '@/assets/listDetail.css'
import '@/assets/tripLog.css'
import { computed, onUnmounted, ref, useTemplateRef, watch } from 'vue'
import { storeToRefs } from 'pinia'
import { useI18n } from 'vue-i18n'
import { useVehicleStore } from '@/stores/vehicle'
import { useTripLogStore } from '@/stores/tripLog'
import { useUiSettingsStore } from '@/stores/settingsUi'
import StatusCard from '@/components/StatusCard.vue'
import CardInfoWrap from '@/components/CardInfoWrap.vue'
import SkeletonCard from '@/components/SkeletonCard.vue'
import SkeletonListRow from '@/components/SkeletonListRow.vue'
import SkeletonTripDetail from '@/components/SkeletonTripDetail.vue'
import TripLogItem from '@/components/TripLogItem.vue'
import TripLogDetail from '@/components/TripLogDetail.vue'
import TripLogActions from '@/components/TripLogActions.vue'
import CommutePlacesModal from '@/components/CommutePlacesModal.vue'
import DetailModal from '@/components/DetailModal.vue'
import TripLogFilterPanel from '@/components/TripLogFilterPanel.vue'
import TripLogSummaryModal from '@/components/TripLogSummaryModal.vue'
import TripLogPurposeCards, { type PurposeCard } from '@/components/TripLogPurposeCards.vue'
import TripLogClassifyModal from '@/components/TripLogClassifyModal.vue'
import FavouriteRouteDialog from '@/components/FavouriteRouteDialog.vue'
import FavouriteRouteSummary from '@/components/FavouriteRouteSummary.vue'
import { useCommutePlacesStore } from '@/stores/commutePlaces'
import { useDriversStore } from '@/stores/drivers'
import { matchesDriver, type DriverFilter } from '@/utils/drivers'
import { useFavouriteRoutesStore } from '@/stores/favouriteRoutes'
import { type TripLogEntry, type TripPurpose } from '@/services/tripLogApi'
import type { FavouriteRoute, FavouriteRouteInput } from '@/services/favouriteRoutesApi'
import { isRunOf, routeDraftFromTrip, routeInput, routeOfTrip } from '@/utils/favouriteRoutes'
import { matchesTripSearch } from '@/utils/tripLogSearch'
import { formatDurationMs } from '@/utils/tripRows'
import { formatNumber } from '@/utils/format'
import {
  currentMonthPeriod,
  distanceShare,
  isSamePeriod,
  periodLabel,
  PURPOSE_CARD_VARIANTS,
  PURPOSE_KEYS,
  type PurposeKey,
  type TripLogPeriod,
} from '@/utils/tripLog'
import { useUnits } from '@/composables/useUnits'
import { useCarLoad } from '@/composables/useCarLoad'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { useInfiniteScroll } from '@/composables/useInfiniteScroll'
import { useListDetail } from '@/composables/useListDetail'
import { useTripRoute } from '@/composables/useTripRoute'
import { useTripElevation } from '@/composables/useTripElevation'
import { useRoomBelow } from '@/composables/useRoomBelow'
import { useReconnect } from '@/composables/useReconnect'
import { useConnection } from '@/composables/useConnection'
import PhoneGpsNotice from '@/components/PhoneGpsNotice.vue'
import ViewHeader from '@/components/ViewHeader.vue'
import { COMMUTE_PLACE_ICONS } from '@/utils/commutePlaces'
import { localeLanguage } from '@/utils/locale'

const { t } = useI18n()
const vehicleStore = useVehicleStore()
const store = useTripLogStore()
// Classifying needs the server: without it the log is only read.
const connection = useConnection()
const commutePlaces = useCommutePlacesStore()
const drivers = useDriversStore()
const favouriteRoutes = useFavouriteRoutesStore()
const uiSettings = useUiSettingsStore()
const units = useUnits()

const errorMessage = useErrorMessage()

const vin = computed(() => vehicleStore.activeVin)

// Kept in the settings, as the map and statistics keep theirs, so the page comes back on the
// period it was left on. The current month is stored as none, so a page left there follows the
// calendar into the next month instead of staying on this one.
const period = computed<TripLogPeriod>({
  get: () => uiSettings.tripLogPeriod ?? currentMonthPeriod(),
  set: (value) => {
    uiSettings.tripLogPeriod = isSamePeriod(value, currentMonthPeriod()) ? null : value
  },
})
const caption = computed(() => periodLabel(period.value))

// How many trips a period holds is only known once they are in, so this is a guess: about what
// fills the screen under the totals.
const SKELETON_ROWS = 8

// True until this car's trips in this period are in, or failed to load: skeletons stand in for
// them. Reloading the trips on screen, after a place changed or back online, leaves them there.
const awaitingLog = computed(() => {
  if (store.loadError) return false
  if (!vin.value) return !vehicleStore.vehiclesListed && !vehicleStore.vehiclesError
  return !store.isLoaded(vin.value, period.value)
})

// Hidden trips stay out of the list unless asked for, as they stay out of the totals and export.
// The starred-only switch, a favourite route and the search narrow what is left; they leave the
// totals alone, as list filters.
const {
  tripLogShowHidden: showHidden,
  tripLogOnlyFavourites: onlyFavourites,
  tripLogRouteId: routeId,
} = storeToRefs(uiSettings)
const search = ref('')
// Not kept in the settings: the drivers are one car's, and a filter is chosen for the moment.
const driverFilter = ref<DriverFilter>(null)
const shown = computed(() => (showHidden.value ? store.entries : store.visibleEntries))
const favouriteCount = computed(() => shown.value.filter((entry) => entry.isFavourite).length)
// A saved route id the car has no route for (another car's, one removed) narrows nothing.
const activeRoute = computed(
  () => favouriteRoutes.routes.find((route) => route.id === routeId.value) ?? null,
)
const listed = computed(() =>
  shown.value.filter(
    (entry) =>
      (!onlyFavourites.value || entry.isFavourite) &&
      (!activeRoute.value || isRunOf(activeRoute.value, entry)) &&
      matchesDriver(entry, driverFilter.value) &&
      matchesTripSearch(
        entry,
        search.value,
        routeOfTrip(favouriteRoutes.routes, entry)?.name ?? null,
      ),
  ),
)
// Why the list is empty: what narrowed it, the narrowest first, or a period without trips.
const emptyText = computed(() => {
  if (shown.value.length === 0) return t('tripLog.empty')
  if (search.value.trim()) return t('tripLog.search.empty')
  if (activeRoute.value) return t('routes.filter.empty')
  if (driverFilter.value !== null) return t('tripLog.filter.driverEmpty')
  return t('tripLog.emptyFavourites')
})

// Newest first on screen, where the trips still to classify are; the store keeps date order.
const newestFirst = computed(() => [...listed.value].reverse())

// A year holds over a thousand trips, so the rows are added as the list scrolls. The totals, the
// search and the detail work on every trip, on screen or not.
const PAGE_SIZE = 30
const {
  displayItems: displayTrips,
  sentinelRef,
  reset: resetList,
} = useInfiniteScroll(newestFirst, PAGE_SIZE)

// Every trip but the newest has a saved trip after it to join with. The newest of a past month
// may too, in the month after; the server says so when there is none.
const newestId = computed(() => store.entries[store.entries.length - 1]?.id)

const placesShown = computed(() => uiSettings.placeNamesEnabled && store.placesAvailable)
const unclassified = computed(() => store.totals.unclassified.trips)
const unclassifiedDistance = computed(
  () => units.value.format('distance', store.totals.unclassified.km) ?? '',
)
// Marking them all needs the server and a log that has finished loading.
const canClassifyAll = computed(
  () => unclassified.value > 0 && !store.loading && connection.reachable,
)

// ── Totals ────────────────────────────────────────────────

const allTrips = computed(() => units.value.measure('distance', store.summary.km))

const purposeCards = computed<PurposeCard[]>(() =>
  PURPOSE_KEYS.map((key) => {
    const total = store.totals[key]
    const share = distanceShare(total, store.summary.km)
    return {
      key,
      title: t(`tripLog.purpose.${key}`),
      description: t(`tripLog.cardDesc.${key}`),
      label: t('tripLog.totalLabel', { purpose: t(`tripLog.purpose.${key}`), n: total.trips }),
      value: units.value.measure('distance', total.km)?.value ?? null,
      // Nothing left to classify is nothing to warn about.
      variant: key === 'unclassified' && total.trips === 0 ? undefined : PURPOSE_CARD_VARIANTS[key],
      share,
      note: t('tripLog.shareOfDistance', { percent: formatNumber(share * 100, 0) }),
      // The unclassified card opens the dialog that marks them all at once.
      ...(key === 'unclassified' && canClassifyAll.value
        ? { clickable: true, subtitle: t('tripLog.classifyOpen') }
        : {}),
    }
  }),
)

// On a phone the four purpose cards would push the trips down a screen, so a card beside
// "All trips" sums them up instead: the share of the distance that has a purpose, over a bar of
// every purpose in its colour. It opens the four cards in a dialog. Wider screens show the four
// cards in the row and never this one.
const purposedShare = computed(() =>
  store.summary.trips === 0 ? null : 1 - distanceShare(store.totals.unclassified, store.summary.km),
)
const purposeSegments = computed(() =>
  purposeCards.value.map((card) => ({ share: card.share, variant: card.variant })),
)
// The bar is a picture, so its parts are spelled out for a screen reader.
const purposeSegmentsLabel = computed(() =>
  purposeCards.value.map((card) => `${card.title} ${card.note}`).join(', '),
)
const purposesOpen = ref(false)

// The driving figures (time, average and longest trip, average speed) wait in a dialog behind the
// "All trips" card, which leaves the trips themselves higher up the page.
const summaryOpen = ref(false)

// ── The trip shown in detail ──────────────────────────────

// Beside the list on a desktop, where a trip is always shown: the newest until another is
// picked. In a dialog on a narrower one, once a trip is picked. Looked up among all trips,
// hidden ones too: a trip just hidden stays in view to show again.
const {
  wide,
  selected,
  inDialog: detailInModal,
  pick: pickTrip,
  clear: closeDetail,
} = useListDetail(
  (id: number) => store.entries.find((e) => e.id === id),
  () => (awaitingLog.value ? undefined : newestFirst.value[0]),
)

const route = useTripRoute(vin, selected)
const elevation = useTripElevation(vin, selected)

// The panel starts below the totals, so it is kept from reaching past the bottom of the window
// until the page scrolls it up; what does not fit scrolls inside it.
useRoomBelow(useTemplateRef<HTMLElement>('detailPanel'))

// What the detail and its buttons show and do, the same beside the list and in the dialog.
const detail = computed(() => {
  const entry = selected.value
  if (!entry) return null
  const shared = {
    entry,
    routePoints: route.points.value,
    placesShown: placesShown.value,
    placesResolving: store.placesResolving,
    saving: store.saving.has(entry.id),
    commutePlaces: commutePlaces.places,
  }
  return {
    props: {
      ...shared,
      routeLoading: route.loading.value,
      routeError: route.error.value,
      elevation: elevation.value,
      drivers: drivers.drivers,
    },
    on: {
      save: (purpose: TripPurpose | null, notes: string | null) => save(entry.id, purpose, notes),
      pickPlace: openPlaces,
      setDriver: (driverId: number | null) => setDriver(entry.id, driverId),
    },
    actions: {
      props: {
        ...shared,
        canJoinNext: entry.id !== newestId.value,
        favouriteRoute: routeOfTrip(favouriteRoutes.routes, entry),
      },
      on: {
        saveRoute: () => openSaveRoute(entry),
        editRoute: (id: number) => openEditRoute(id),
        setHidden: (hidden: boolean) => setHidden(entry.id, hidden),
        setFavourite: (favourite: boolean) => setFavourite(entry.id, favourite),
        joinNext: () => joinNext(entry.id),
        unjoin: () => unjoin(entry.id),
      },
    },
  }
})

// ── Loading ───────────────────────────────────────────────

function lookUpPlaces() {
  if (vin.value && placesShown.value)
    void store.resolvePlaces(vin.value, localeLanguage(uiSettings.locale))
}

async function loadCar(carVin: string) {
  void commutePlaces.fetchPlaces(carVin)
  void drivers.fetchDrivers(carVin)
  void favouriteRoutes.fetchRoutes(carVin)
  await store.fetchLog(carVin, period.value)
  // Asked for from another page (a visit to a place), which also set the period it is in.
  if (store.tripToShow !== null && carVin === vin.value) {
    pickTrip(store.tripToShow)
    store.tripToShow = null
  }
  lookUpPlaces()
}

// ── Home and work ─────────────────────────────────────────

// The places dialog opens from the header, on the list of places (the same dialog as Settings >
// Vehicle), or from a trip's end, with a new place started there.
const placesOpen = ref(false)
const pick = ref<{ latitude: number; longitude: number } | null>(null)

function openPlaces(latitude: number, longitude: number) {
  pick.value = { latitude, longitude }
  placesOpen.value = true
}

function openPlaceList() {
  pick.value = null
  placesOpen.value = true
}

// ── Favourite routes ──────────────────────────────────────

// A trip's two ends saved as a route, or a route changed from a trip that runs it or from the
// summary of the route the list is narrowed to. One dialog for both.
const routeDialog = ref<{ draft: FavouriteRouteInput; routeId: number | null } | null>(null)

function openSaveRoute(entry: TripLogEntry) {
  const draft = routeDraftFromTrip(entry, (from, to) => t('routes.defaultName', { from, to }))
  routeDialog.value = { draft, routeId: null }
}

function openEditRoute(id: number) {
  const saved = favouriteRoutes.routes.find((route) => route.id === id)
  if (saved) routeDialog.value = { draft: routeInput(saved), routeId: id }
}

// A route removed while the list is narrowed to it lists every trip again.
function routeRemoved(id: number) {
  routeDialog.value = null
  if (routeId.value === id) routeId.value = null
}

// The summary of the route the list is narrowed to: its usual time on a card, its figures and the
// time each run took in a dialog behind it. Every run counts there, whatever the period.
const routeSummaryOpen = ref(false)
const routeRuns = computed(() =>
  activeRoute.value ? (favouriteRoutes.runs.get(activeRoute.value.id)?.runs ?? null) : null,
)

// Asked for every time it opens, as there may have been a run since; what an earlier time brought
// shows meanwhile.
function openRouteSummary() {
  routeSummaryOpen.value = true
  fetchRouteRuns()
}

function fetchRouteRuns() {
  if (activeRoute.value && vin.value)
    void favouriteRoutes.fetchRuns(vin.value, activeRoute.value.id)
}

function editShownRoute(route: FavouriteRoute) {
  routeSummaryOpen.value = false
  openEditRoute(route.id)
}

const routeCard = computed(() => {
  const shownRoute = activeRoute.value
  if (!shownRoute) return null
  const s = shownRoute.summary
  return {
    value: s.typicalSeconds === null ? null : formatDurationMs(s.typicalSeconds * 1000, t),
    note: t('routes.runs', s.runs),
  }
})

// A place changed, here or in the settings, so trips may have been labelled or unlabelled: show
// the log as it is now.
async function reloadLog() {
  if (!vin.value) return
  await store.fetchLog(vin.value, period.value)
  lookUpPlaces()
}

const { reload } = useCarLoad(loadCar)
// Another period or car shows other trips: the newest of those, not one picked before.
watch(period, () => {
  closeDetail()
  void reload()
})
watch(vin, () => {
  closeDetail()
  driverFilter.value = null
})
// What lists other trips starts at the top again; a change to a trip leaves the list as it is.
watch([period, vin, search, driverFilter, onlyFavourites, showHidden, routeId], resetList)
watch(() => commutePlaces.revision, reloadLog)
watch(() => drivers.revision, reloadLog)
// Back from offline: the server's log replaces the saved one.
useReconnect(reloadLog)

// Switching place names off stops the lookups and shows coordinates; switching them back on asks
// for whatever this page is still missing.
watch(
  () => uiSettings.placeNamesEnabled,
  (on) => {
    if (on) lookUpPlaces()
    else store.stopResolvingPlaces()
  },
)

onUnmounted(() => store.stopResolvingPlaces())

function save(id: number, purpose: TripPurpose | null, notes: string | null) {
  if (vin.value) void store.updateEntry(vin.value, id, purpose, notes)
}

function setHidden(id: number, hidden: boolean) {
  if (vin.value) void store.setHidden(vin.value, id, hidden)
}

function setFavourite(id: number, favourite: boolean) {
  if (vin.value) void store.setFavourite(vin.value, id, favourite)
}

function setDriver(id: number, driverId: number | null) {
  if (vin.value) void store.setDriver(vin.value, id, driverId)
}

// Joining two trips, and undoing a join (which loses what changed on the joined trip since), each
// ask for a second tap in the trip's detail first.
async function joinNext(id: number) {
  if (vin.value) await store.mergeWithNext(vin.value, id)
}

async function unjoin(id: number) {
  if (vin.value && (await store.unjoin(vin.value, id))) void reloadLog()
}

// Every unclassified trip at once, from a dialog behind the unclassified card. On a phone that card
// sits in the dialog of purposes, which makes way for this one.
const classifyOpen = ref(false)

function openPurpose(key: PurposeKey) {
  if (key !== 'unclassified' || !canClassifyAll.value) return
  purposesOpen.value = false
  classifyOpen.value = true
}

function closeClassify() {
  if (store.saving.size === 0) classifyOpen.value = false
}

async function classifyAll(purpose: TripPurpose) {
  if (vin.value) await store.classifyUnclassified(vin.value, purpose)
  classifyOpen.value = false
}
</script>

<template>
  <div class="view-container">
    <ViewHeader :title="t('tripLog.title')" :caption="caption" :subtitle="t('tripLog.subtitle')">
      <template #actions>
        <button
          type="button"
          class="btn btn-outline-secondary"
          aria-haspopup="dialog"
          :title="t('tripLog.places.title')"
          @click="openPlaceList"
        >
          <font-awesome-icon :icon="COMMUTE_PLACE_ICONS.home" /><span class="btn__label">{{
            t('tripLog.places.title')
          }}</span>
        </button>
        <TripLogFilterPanel
          v-model:period="period"
          v-model:show-hidden="showHidden"
          v-model:only-favourites="onlyFavourites"
          v-model:route-id="routeId"
          v-model:driver="driverFilter"
          :hidden-count="store.hiddenCount"
          :favourite-count="favouriteCount"
          :routes="favouriteRoutes.routes"
          :drivers="drivers.drivers"
        />
      </template>
    </ViewHeader>

    <PhoneGpsNotice />

    <!-- The route the list is narrowed to, above the totals: its usual time, and its figures
         and the time each run took behind it. -->
    <div v-if="activeRoute && routeCard" class="trip-log-route">
      <StatusCard
        icon="route"
        :label="activeRoute.name"
        :value="routeCard.value"
        :note="routeCard.note"
        :subtitle="t('routes.summary.open')"
        variant="info"
        clickable
        @click="openRouteSummary"
      />
    </div>

    <section class="trip-log-totals" :aria-label="t('tripLog.totalsLabel')">
      <CardInfoWrap
        class="trip-log-totals__all"
        :title="t('tripLog.allTripsTitle')"
        :description="t('tripLog.cardDesc.allTrips')"
      >
        <SkeletonCard v-if="awaitingLog" icon="car" />
        <StatusCard
          v-else
          icon="car"
          :label="t('tripLog.allTrips', { n: store.summary.trips })"
          :value="allTrips?.value ?? null"
          :unit="allTrips?.unit"
          :subtitle="t('tripLog.summary.open')"
          clickable
          @click="summaryOpen = true"
        />
      </CardInfoWrap>
      <!-- Only a phone draws this one, and only a wider screen the four cards after it (see the
           Phones section of tripLog.css). -->
      <CardInfoWrap
        class="trip-log-totals__purposes"
        :title="t('tripLog.withPurpose')"
        :description="t('tripLog.cardDesc.withPurpose')"
      >
        <SkeletonCard v-if="awaitingLog" icon="chart-pie" bar />
        <StatusCard
          v-else
          icon="chart-pie"
          :label="t('tripLog.withPurpose')"
          :value="purposedShare === null ? null : formatNumber(purposedShare * 100, 0)"
          unit="%"
          :subtitle="t('tripLog.purposesOpen')"
          :segments="purposeSegments"
          :share-label="purposeSegmentsLabel"
          clickable
          @click="purposesOpen = true"
        />
      </CardInfoWrap>
      <TripLogPurposeCards :cards="purposeCards" :loading="awaitingLog" @open="openPurpose" />
    </section>

    <p v-if="!placesShown" class="text-xs text-muted">{{ t('tripLog.placesOff') }}</p>
    <p v-if="store.actionError" class="text-sm text-danger" role="alert">
      {{ errorMessage(store.actionError) }}
    </p>

    <label v-if="awaitingLog || shown.length > 0" class="trip-log-search">
      <font-awesome-icon icon="magnifying-glass" class="trip-log-search__icon" aria-hidden="true" />
      <input
        v-model="search"
        type="search"
        class="form-control trip-log-search__input"
        :placeholder="t('tripLog.search.placeholder')"
        :aria-label="t('tripLog.search.label')"
      />
    </label>

    <div v-if="store.loadError" class="empty-state text-danger" role="alert">
      {{ errorMessage(store.loadError) }}
    </div>
    <div v-else-if="!awaitingLog && listed.length === 0" class="empty-state">
      {{ emptyText }}
    </div>
    <div v-else class="list-detail" :aria-busy="awaitingLog">
      <ul v-if="awaitingLog" class="list-detail__list" aria-hidden="true">
        <SkeletonListRow v-for="n in SKELETON_ROWS" :key="n" />
      </ul>
      <ul v-else class="list-detail__list">
        <TripLogItem
          v-for="entry in displayTrips"
          :key="entry.id"
          :entry="entry"
          :places-shown="placesShown"
          :places-resolving="store.placesResolving"
          :saving="store.saving.has(entry.id)"
          :commute-places="commutePlaces.places"
          :selected="selected?.id === entry.id"
          @select="pickTrip(entry.id)"
        />
        <li ref="sentinelRef" class="list-detail__end" aria-hidden="true" />
      </ul>

      <aside
        v-if="wide && (awaitingLog || detail)"
        ref="detailPanel"
        class="list-detail__panel"
        :aria-label="t('tripLog.detail.title')"
      >
        <SkeletonTripDetail v-if="awaitingLog" />
        <template v-else-if="detail">
          <TripLogDetail v-bind="detail.props" v-on="detail.on" />
          <TripLogActions v-bind="detail.actions.props" v-on="detail.actions.on" />
        </template>
      </aside>
    </div>

    <DetailModal :open="detailInModal" :title="t('tripLog.detail.title')" wide @close="closeDetail">
      <TripLogDetail v-if="detailInModal && detail" v-bind="detail.props" v-on="detail.on" />
      <template #footer>
        <TripLogActions
          v-if="detailInModal && detail"
          v-bind="detail.actions.props"
          v-on="detail.actions.on"
        />
      </template>
    </DetailModal>

    <TripLogSummaryModal
      :open="summaryOpen"
      :summary="store.summary"
      @close="summaryOpen = false"
    />

    <DetailModal
      :open="purposesOpen"
      :title="t('tripLog.totalsLabel')"
      @close="purposesOpen = false"
    >
      <div class="trip-log-purposes">
        <TripLogPurposeCards :cards="purposeCards" @open="openPurpose" />
      </div>
    </DetailModal>

    <TripLogClassifyModal
      :open="classifyOpen"
      :trips="unclassified"
      :distance="unclassifiedDistance"
      :busy="store.saving.size > 0"
      @classify="classifyAll"
      @close="closeClassify"
    />

    <CommutePlacesModal
      :open="placesOpen"
      :vin="vin"
      :pick="pick"
      :fallback-center="vehicleStore.currentPosition"
      @close="placesOpen = false"
    />

    <DetailModal
      :open="routeSummaryOpen"
      :title="t('routes.summary.title')"
      wide
      @close="routeSummaryOpen = false"
    >
      <FavouriteRouteSummary
        v-if="routeSummaryOpen && activeRoute"
        :route="activeRoute"
        :runs="routeRuns"
        :runs-loading="favouriteRoutes.runsLoading"
        :runs-error="favouriteRoutes.runsError"
        :scale="vehicleStore.energyCounterScale"
        @retry="fetchRouteRuns"
      />
      <template #footer>
        <button
          v-if="connection.reachable && activeRoute"
          type="button"
          class="btn btn-primary"
          @click="editShownRoute(activeRoute)"
        >
          <font-awesome-icon icon="pen-to-square" />{{ t('routes.edit') }}
        </button>
      </template>
    </DetailModal>

    <FavouriteRouteDialog
      v-if="vin"
      :open="routeDialog !== null"
      :vin="vin"
      :draft="routeDialog?.draft ?? null"
      :route-id="routeDialog?.routeId ?? null"
      @close="routeDialog = null"
      @saved="routeDialog = null"
      @removed="routeRemoved"
    />
  </div>
</template>
