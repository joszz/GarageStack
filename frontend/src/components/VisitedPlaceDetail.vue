<script setup lang="ts">
import { computed, ref, shallowRef, toRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import {
  visitedPlacesApi,
  type PlaceVisit,
  type VisitedPeriod,
  type VisitedPlace,
} from '@/services/visitedPlacesApi'
import type { DetailFigure } from '@/utils/detailFigures'
import { addressLabel } from '@/utils/places'
import { formatDate, formatTime } from '@/utils/format'
import { tripLogYears } from '@/utils/tripLog'
import { formatStay, visitedPlaceIcon, visitedPlaceName } from '@/utils/visitedPlaces'
import { useConnection } from '@/composables/useConnection'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { useInfiniteScroll } from '@/composables/useInfiniteScroll'
import { useUnits } from '@/composables/useUnits'
import DetailFigureList from './DetailFigureList.vue'

// One place of the dialog's list: what its visits add up to, and every one of them.
const props = defineProps<{
  vin: string
  place: VisitedPlace
  period: VisitedPeriod
}>()

const emit = defineEmits<{
  (e: 'back'): void
  (e: 'save'): void
  (e: 'openTrip', visit: PlaceVisit): void
}>()

const { t } = useI18n()
const units = useUnits()
const connection = useConnection()
const errorMessage = useErrorMessage()

const name = computed(() => visitedPlaceName(props.place, t))
// Under a saved place's name; without one the address is the name.
const address = computed(() => (props.place.saved ? addressLabel(props.place.address) : null))

const figures = computed((): DetailFigure[] => {
  const { visits, lastVisitAt, typicalStayMinutes: stay } = props.place
  return [
    {
      key: 'visits',
      icon: 'location-dot',
      label: t('visitedPlaces.visitCount'),
      measure: { value: String(visits), unit: '' },
    },
    {
      key: 'last',
      icon: 'calendar-days',
      label: t('visitedPlaces.lastVisit'),
      measure: { value: formatDate(lastVisitAt), unit: '' },
    },
    {
      key: 'stay',
      icon: 'hourglass-half',
      label: t('visitedPlaces.usualStay'),
      measure: stay === null ? null : { value: formatStay(stay, t), unit: '' },
      title: t('visitedPlaces.usualStayHint'),
    },
  ]
})

const visits = shallowRef<readonly PlaceVisit[]>([])
const loading = ref(false)
const error = ref<string | null>(null)
let request = 0

async function load() {
  const current = ++request
  loading.value = true
  error.value = null
  try {
    const list = await visitedPlacesApi.visits(props.vin, props.place.latestTripId, props.period)
    if (current === request) visits.value = list
  } catch (e) {
    if (current === request) error.value = errorMessage(e)
  } finally {
    if (current === request) loading.value = false
  }
}
watch(() => [props.vin, props.place.latestTripId, props.place.visits], load, { immediate: true })

const PAGE_SIZE = 30
const { displayItems, sentinelRef } = useInfiniteScroll(toRef(visits), PAGE_SIZE)

// The trip log goes back only so many years.
const loggedYears = tripLogYears()
const isInLog = (visit: PlaceVisit) => loggedYears.includes(new Date(visit.startedAt).getFullYear())
</script>

<template>
  <div class="visited-place">
    <button type="button" class="btn btn-outline-secondary btn-sm" @click="emit('back')">
      <font-awesome-icon icon="chevron-left" />{{ t('visitedPlaces.back') }}
    </button>

    <h3 class="visited-place__name">
      <font-awesome-icon :icon="visitedPlaceIcon(place)" aria-hidden="true" />{{ name }}
    </h3>
    <p v-if="address" class="visited-place__address text-sm text-muted">{{ address }}</p>

    <DetailFigureList :figures="figures" />

    <div v-if="!place.saved && connection.reachable" class="visited-place__save">
      <button type="button" class="btn btn-primary btn-sm" @click="emit('save')">
        <font-awesome-icon icon="plus" />{{ t('visitedPlaces.save') }}
      </button>
      <p class="text-sm text-muted">{{ t('visitedPlaces.saveHint') }}</p>
    </div>

    <p v-if="error" class="text-sm text-danger" role="alert">
      {{ error }}
      <button type="button" class="btn btn-outline-secondary btn-sm" @click="load">
        {{ t('common.retry') }}
      </button>
    </p>
    <p v-else-if="loading && visits.length === 0" class="text-sm text-muted" aria-live="polite">
      {{ t('common.loading') }}
    </p>
    <ul v-else class="visited-list">
      <li v-for="visit in displayItems" :key="visit.tripId">
        <button
          type="button"
          class="visited-row"
          :disabled="!isInLog(visit)"
          :title="t('visitedPlaces.openTrip')"
          @click="emit('openTrip', visit)"
        >
          <span class="visited-row__name"
            >{{ formatDate(visit.arrivedAt) }}
            <span class="text-muted">{{ formatTime(visit.arrivedAt) }}</span></span
          >
          <span class="visited-row__line text-sm text-muted">{{
            visit.stayMinutes === null
              ? '-'
              : t('visitedPlaces.stayed', { duration: formatStay(visit.stayMinutes, t) })
          }}</span>
          <span class="visited-row__value">{{ units.format('distance', visit.distanceKm) }}</span>
          <font-awesome-icon
            icon="chevron-right"
            class="visited-row__chevron text-muted"
            aria-hidden="true"
          />
        </button>
      </li>
      <li ref="sentinelRef" class="visited-list__end" aria-hidden="true"></li>
    </ul>
  </div>
</template>
