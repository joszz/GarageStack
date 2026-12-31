<script setup lang="ts">
import { computed, toRef } from 'vue'
import { useI18n } from 'vue-i18n'
import type { TripLogEntry } from '@/services/tripLogApi'
import type { CommutePlace } from '@/services/commutePlacesApi'
import type { FavouriteRoute } from '@/services/favouriteRoutesApi'
import type { TripPoint } from '@/services/vehicleApi'
import { formatDate } from '@/utils/format'
import { tripGpx, tripGpxFileName } from '@/utils/gpx'
import { downloadGpx } from '@/utils/download'
import { PHONE_MEDIA_QUERY } from '@/utils/viewport'
import { useConnection } from '@/composables/useConnection'
import { useMediaQuery } from '@/composables/useMediaQuery'
import { useTripEnds } from '@/composables/useTripEnds'
import ConfirmButton from './ConfirmButton.vue'

// What can be done with the trip in the detail: under it in the panel beside the list, in the
// footer of the dialog on a narrower window. Editing the route and opening it on the map are
// buttons on the route preview. On a phone the star, the download and hiding go by their icon
// alone and the other labels are cut to a word, so that the buttons fit on one line.
const props = defineProps<{
  entry: TripLogEntry
  /** The route's fixes, for the GPX file; null while loading or unavailable. */
  routePoints: readonly TripPoint[] | null
  /** False when place names are switched off: the GPX file then names the ends by coordinates. */
  placesShown: boolean
  placesResolving: boolean
  commutePlaces: readonly CommutePlace[]
  saving: boolean
  /** A saved trip follows this one, so it can be joined with it. */
  canJoinNext: boolean
  /** The favourite route this trip is a run of; null for none. */
  favouriteRoute?: Pick<FavouriteRoute, 'id' | 'name'> | null
}>()

const emit = defineEmits<{
  (e: 'setHidden', hidden: boolean): void
  (e: 'setFavourite', favourite: boolean): void
  /** Asks to save the trip's two ends as a favourite route; the page opens the dialog. */
  (e: 'saveRoute'): void
  /** Asks to rename, resize or remove the favourite route this trip is a run of. */
  (e: 'editRoute', id: number): void
  /** Joins it with the trip after it, once a second tap confirmed. */
  (e: 'joinNext'): void
  /** Undoes the join that made this trip, once a second tap confirmed: later changes are lost. */
  (e: 'unjoin'): void
}>()

const { t } = useI18n()
const connection = useConnection()
const isPhone = useMediaQuery(PHONE_MEDIA_QUERY)

const { from, to } = useTripEnds({
  entry: toRef(props, 'entry'),
  placesShown: toRef(props, 'placesShown'),
  placesResolving: toRef(props, 'placesResolving'),
  commutePlaces: toRef(props, 'commutePlaces'),
})

const starLabel = computed(() =>
  props.entry.isFavourite ? t('tripLog.unstar') : t('tripLog.star'),
)
const hideLabel = computed(() => (props.entry.isHidden ? t('tripLog.show') : t('tripLog.hide')))

// The route as the preview draws it, fixes the phone added and points placed by hand included.
// It is built from what the page already holds, so it downloads without the server too.
const canDownloadGpx = computed(() => (props.routePoints?.length ?? 0) > 1)

/** The full label as the name of a button that shows less of it. */
function nameOnPhone(label: string): string | undefined {
  return isPhone.value ? label : undefined
}

function downloadRoute() {
  const points = props.routePoints
  if (!points || points.length < 2) return
  const name = t('tripLog.gpx.name', {
    date: formatDate(props.entry.startedAt),
    from: from.value.label ?? '',
    to: to.value.label ?? '',
  })
  downloadGpx(tripGpxFileName(props.entry.startedAt), tripGpx(name, points))
}
</script>

<template>
  <div v-if="connection.reachable || canDownloadGpx" class="trip-log-actions">
    <button
      v-if="connection.reachable"
      type="button"
      class="btn btn-outline-secondary btn-sm trip-log-actions__star"
      :class="{
        'trip-log-actions__star--on': entry.isFavourite,
        'trip-log-actions__icon': isPhone,
      }"
      :disabled="saving"
      :aria-pressed="entry.isFavourite"
      :aria-label="nameOnPhone(starLabel)"
      :title="entry.isFavourite ? nameOnPhone(starLabel) : t('tripLog.starHint')"
      @click="emit('setFavourite', !entry.isFavourite)"
    >
      <font-awesome-icon icon="star" /><template v-if="!isPhone">{{ starLabel }}</template>
    </button>
    <button
      v-if="canDownloadGpx"
      type="button"
      class="btn btn-outline-secondary btn-sm"
      :class="{ 'trip-log-actions__icon': isPhone }"
      :aria-label="nameOnPhone(t('tripLog.gpx.download'))"
      :title="t('tripLog.gpx.hint')"
      @click="downloadRoute"
    >
      <font-awesome-icon icon="download" /><template v-if="!isPhone">{{
        t('tripLog.gpx.download')
      }}</template>
    </button>
    <button
      v-if="connection.reachable"
      type="button"
      class="btn btn-outline-secondary btn-sm"
      :class="{ 'trip-log-actions__icon': isPhone }"
      :disabled="saving"
      :aria-label="nameOnPhone(hideLabel)"
      :title="entry.isHidden ? nameOnPhone(hideLabel) : t('tripLog.hideHint')"
      @click="emit('setHidden', !entry.isHidden)"
    >
      <font-awesome-icon :icon="entry.isHidden ? 'eye' : 'eye-slash'" /><template v-if="!isPhone">{{
        hideLabel
      }}</template>
    </button>
    <button
      v-if="favouriteRoute"
      type="button"
      class="btn btn-outline-secondary btn-sm trip-log-actions__route"
      :disabled="!connection.reachable"
      :aria-label="nameOnPhone(t('routes.runOf', { name: favouriteRoute.name }))"
      :title="t('routes.runOfHint')"
      @click="emit('editRoute', favouriteRoute.id)"
    >
      <font-awesome-icon icon="route" /><span class="trip-log-actions__name">{{
        isPhone ? favouriteRoute.name : t('routes.runOf', { name: favouriteRoute.name })
      }}</span>
    </button>
    <button
      v-else-if="connection.reachable"
      type="button"
      class="btn btn-outline-secondary btn-sm"
      :disabled="saving"
      :aria-label="nameOnPhone(t('routes.save'))"
      :title="t('routes.saveHint')"
      @click="emit('saveRoute')"
    >
      <font-awesome-icon icon="route" />{{ isPhone ? t('routes.saveShort') : t('routes.save') }}
    </button>
    <ConfirmButton
      v-if="connection.reachable && canJoinNext"
      class="btn-outline-secondary btn-sm"
      :disabled="saving"
      :title="t('tripLog.joinNextHint')"
      icon="link"
      :label="isPhone ? t('tripLog.joinNextShort') : t('tripLog.joinNext')"
      :aria-label="nameOnPhone(t('tripLog.joinNext'))"
      :confirm-label="t('tripLog.joinNextConfirm')"
      :confirm-hint="t('tripLog.joinNextHint')"
      @confirm="emit('joinNext')"
    />
    <ConfirmButton
      v-if="connection.reachable && entry.isJoined"
      class="btn-outline-secondary btn-sm"
      :disabled="saving"
      :title="t('tripLog.unjoinHint')"
      icon="link-slash"
      :label="t('tripLog.unjoin')"
      :confirm-label="t('tripLog.unjoinConfirm')"
      :confirm-hint="t('tripLog.unjoinHint')"
      @confirm="emit('unjoin')"
    />
  </div>
</template>
