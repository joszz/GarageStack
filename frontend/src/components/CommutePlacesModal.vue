<script setup lang="ts">
import '@/assets/commutePlaces.css'
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { LCircle, LMap, LMarker } from '@vue-leaflet/vue-leaflet'
import type { LatLng as LeafletLatLng, LeafletMouseEvent } from 'leaflet'
import DetailModal from './DetailModal.vue'
import ConfirmButton from './ConfirmButton.vue'
import ChipGroup from './ChipGroup.vue'
import MapAim from './MapAim.vue'
import RangeControl from './RangeControl.vue'
import SettingsToggle from './SettingsToggle.vue'
import { useCommutePlacesStore } from '@/stores/commutePlaces'
import { useVehicleStore } from '@/stores/vehicle'
import { mayPlugIn } from '@/utils/vehicleType'
import { formatNumber } from '@/utils/format'
import {
  COMMUTE_PLACE_KINDS,
  COMMUTE_PLACE_LABEL_MAX_LENGTH,
  COMMUTE_PLUG_IN,
  COMMUTE_RADIUS,
  type CommutePlace,
  type CommutePlaceChange,
  type CommutePlaceKind,
} from '@/services/commutePlacesApi'
import { TRIP_PURPOSES, type TripPurpose } from '@/services/tripLogApi'
import { COMMUTE_PLACE_ICONS, commutePlaceName } from '@/utils/commutePlaces'
import { PURPOSE_ICONS } from '@/utils/tripLog'
import { DEFAULT_MAP_CENTER, type LeafletMap } from '@/utils/leaflet'
import type { ChipOption } from '@/utils/chips'
import { useLeafletMap } from '@/composables/useLeafletMap'
import { useBasemap } from '@/composables/useBasemap'
import { useUnits } from '@/composables/useUnits'
import { useErrorMessage } from '@/composables/useErrorMessage'

const props = defineProps<{
  open: boolean
  vin: string | null
  /** A trip end to start a new place at, when opened from the trip log; null opens the list. */
  pick: { latitude: number; longitude: number } | null
  /** Where a new place starts without a trip end to start from: the car's last position. */
  fallbackCenter: [number, number] | null
}>()

const emit = defineEmits<{
  (e: 'close'): void
  /** A place was added, changed or removed, and these trips were re-labelled. */
  (e: 'changed', change: CommutePlaceChange): void
}>()

const { t } = useI18n()
const store = useCommutePlacesStore()
const vehicleStore = useVehicleStore()
// Only a car that charges from a plug has anything to be reminded of.
const offersPlugIn = computed(() => mayPlugIn(vehicleStore.effectiveVehicleType))
const units = useUnits()
const errorMessage = useErrorMessage()

interface Draft {
  id?: number
  kind: CommutePlaceKind
  label: string
  /** What trips to and from the place are for; only another place has one. */
  purpose: TripPurpose | null
  latitude: number
  longitude: number
  radiusMeters: number
  notify: boolean
  /** Whether leaving the car here unplugged sends a reminder, and below which charge level. */
  plugIn: boolean
  plugInBelowPercent: number
}

// Null shows the list; a draft shows the editor for a new or an existing place.
const draft = ref<Draft | null>(null)
const lastChange = ref<CommutePlaceChange | null>(null)
// Fixed while a place is edited: moving the pin should not pan the map out from under the pointer.
const mapCenter = ref<[number, number]>(DEFAULT_MAP_CENTER)
// The pin is placed by clicking the map, dragging it, or aiming the map with the keyboard (MapAim),
// so it is no button to stop at; the hint above the map says what it is for.
const MAP_OPTIONS = { keyboardPanDelta: 20 } as const
const PIN_OPTIONS = { keyboard: false, alt: '' } as const

const { mapInstance, bindMapReady } = useLeafletMap()
useBasemap(mapInstance)

function startDraft(next: Draft) {
  draft.value = next
  mapCenter.value = [next.latitude, next.longitude]
}

const hasHome = computed(() => store.places.some((p) => p.kind === 'home'))

// One home per car: only the place that already is home can stay home. A car that has two homes
// from before this rule keeps both editable.
const homeTaken = computed(() => {
  const editing = store.places.find((p) => p.id === draft.value?.id)
  return editing?.kind !== 'home' && hasHome.value
})

// The first place someone sets is usually home; after that, work; after that, anywhere else.
function newDraft(latitude: number, longitude: number, kind?: CommutePlaceKind): Draft {
  const hasWork = store.places.some((p) => p.kind === 'work')
  const chosen = kind ?? (!hasHome.value ? 'home' : hasWork ? 'other' : 'work')
  return {
    kind: chosen,
    label: '',
    purpose: chosen === 'other' ? 'private' : null,
    latitude,
    longitude,
    radiusMeters: COMMUTE_RADIUS.default,
    notify: false,
    plugIn: false,
    plugInBelowPercent: COMMUTE_PLUG_IN.default,
  }
}

function add(kind: CommutePlaceKind) {
  const [latitude, longitude] = props.fallbackCenter ?? DEFAULT_MAP_CENTER
  startDraft(newDraft(latitude, longitude, kind))
}

function edit(place: CommutePlace) {
  startDraft({
    ...place,
    label: place.label ?? '',
    plugIn: place.plugInBelowPercent !== null,
    plugInBelowPercent: place.plugInBelowPercent ?? COMMUTE_PLUG_IN.default,
  })
}

watch(
  () => props.open,
  (open) => {
    if (!open) return
    lastChange.value = null
    // The page around it loads the places. Where that failed, opening the dialog tries again.
    if (store.loadError && props.vin) void store.fetchPlaces(props.vin)
    if (props.pick) startDraft(newDraft(props.pick.latitude, props.pick.longitude))
    else draft.value = null
  },
)

// Only another place has a purpose of its own: home and work are labelled by the commute rule.
watch(
  () => draft.value?.kind,
  (kind) => {
    if (!draft.value) return
    draft.value.purpose = kind === 'other' ? (draft.value.purpose ?? 'private') : null
  },
)

const isOther = computed(() => draft.value?.kind === 'other')

// A place of its own is told apart by its name, so it cannot be saved without one.
const canSave = computed(() => {
  const d = draft.value
  if (!d) return false
  return d.kind !== 'other' || (d.label.trim() !== '' && d.purpose !== null)
})

const purposeOptions = computed((): ChipOption<TripPurpose>[] =>
  TRIP_PURPOSES.map((purpose) => ({
    value: purpose,
    label: t(`tripLog.purpose.${purpose}`),
    icon: PURPOSE_ICONS[purpose],
  })),
)

function moveTo(latLng: Pick<LeafletLatLng, 'lat' | 'lng'>) {
  if (!draft.value) return
  draft.value.latitude = latLng.lat
  draft.value.longitude = latLng.lng
}

function onMapClick(event: LeafletMouseEvent) {
  moveTo(event.latlng)
}

function onMapReady(map: LeafletMap) {
  bindMapReady(map)
}

const pin = computed<[number, number] | null>(() =>
  draft.value ? [draft.value.latitude, draft.value.longitude] : null,
)

const kindOptions = computed((): ChipOption<CommutePlaceKind>[] =>
  COMMUTE_PLACE_KINDS.map((kind) => ({
    value: kind,
    label: t(`tripLog.places.kind.${kind}`),
    icon: COMMUTE_PLACE_ICONS[kind],
    disabled: kind === 'home' && homeTaken.value,
  })),
)

const title = computed(() => {
  if (!draft.value) return t('tripLog.places.title')
  return draft.value.id === undefined ? t('tripLog.places.addTitle') : t('tripLog.places.editTitle')
})

function placeName(place: CommutePlace): string {
  return commutePlaceName(place, t)
}

function percentText(percent: number): string {
  return `${formatNumber(percent, 0)}%`
}

function radiusText(meters: number): string {
  return units.value.format('distance', meters / 1000, { decimals: 2 }) ?? ''
}

// What the list says under a place: where its trips end for home and work, and for another place
// what they are for.
function placeSummary(place: CommutePlace): string {
  const distance = radiusText(place.radiusMeters)
  return place.purpose
    ? t('tripLog.places.otherSummary', { purpose: t(`tripLog.purpose.${place.purpose}`), distance })
    : t('tripLog.places.within', { distance })
}

const changeText = computed(() => {
  const change = lastChange.value
  if (!change) return null
  const parts: string[] = []
  if (change.marked > 0) parts.push(t('tripLog.places.marked', change.marked))
  if (change.cleared > 0) parts.push(t('tripLog.places.cleared', change.cleared))
  return parts.length ? parts.join(' ') : t('tripLog.places.noChange')
})

function done(change: CommutePlaceChange | null) {
  if (!change) return
  lastChange.value = change
  draft.value = null
  emit('changed', change)
}

async function save() {
  if (!props.vin || !draft.value || !canSave.value) return
  const { id, kind, label, purpose, latitude, longitude, radiusMeters, notify } = draft.value
  const { plugIn, plugInBelowPercent } = draft.value
  const trimmed = label.trim()
  done(
    await store.savePlace(
      props.vin,
      {
        kind,
        label: trimmed === '' ? null : trimmed,
        purpose,
        latitude,
        longitude,
        radiusMeters,
        notify,
        plugInBelowPercent: plugIn ? plugInBelowPercent : null,
      },
      id,
    ),
  )
}

async function remove() {
  const id = draft.value?.id
  if (!props.vin || id === undefined) return
  done(await store.removePlace(props.vin, id))
}

function close() {
  draft.value = null
  emit('close')
}
</script>

<template>
  <DetailModal :open="open" :title="title" wide @close="close">
    <template v-if="!draft">
      <p class="text-muted text-sm commute-places__intro">{{ t('tripLog.places.intro') }}</p>

      <p v-if="changeText" class="text-sm commute-places__change" role="status">
        <font-awesome-icon icon="check" />{{ changeText }}
      </p>

      <p v-if="store.loadError" class="text-danger text-sm" role="alert">
        {{ errorMessage(store.loadError) }}
      </p>
      <p v-else-if="!store.loading && store.places.length === 0" class="text-sm text-muted">
        {{ t('tripLog.places.empty') }}
      </p>
      <div v-if="store.places.length > 0" class="detail-list">
        <button
          v-for="place in store.places"
          :key="place.id"
          type="button"
          class="detail-list__item detail-list__item--link"
          :aria-label="t('tripLog.places.editPlace', { place: placeName(place) })"
          @click="edit(place)"
        >
          <font-awesome-icon
            :icon="COMMUTE_PLACE_ICONS[place.kind]"
            class="detail-list__item-icon"
          />
          <span class="detail-list__item-value">{{ placeName(place) }}</span>
          <span class="detail-list__item-sep">-</span>
          <span class="detail-list__item-label">{{ placeSummary(place) }}</span>
          <span class="commute-places__flags">
            <font-awesome-icon
              v-if="place.notify"
              icon="bell"
              class="commute-places__notify"
              :title="t('tripLog.places.notifies')"
            />
            <font-awesome-icon
              v-if="place.plugInBelowPercent !== null"
              icon="plug"
              class="commute-places__plug-in"
              :title="
                t('tripLog.places.remindsBelow', {
                  percent: percentText(place.plugInBelowPercent),
                })
              "
            />
          </span>
        </button>
      </div>
    </template>

    <form v-else class="form-stack" @submit.prevent="save">
      <ChipGroup
        v-model="draft.kind"
        :options="kindOptions"
        :group-label="t('tripLog.places.kindLabel')"
      />
      <p v-if="homeTaken" class="text-xs text-muted">{{ t('tripLog.places.homeTaken') }}</p>

      <div class="form-group">
        <label for="commute-place-label">{{
          t(isOther ? 'tripLog.places.labelOther' : 'tripLog.places.label')
        }}</label>
        <input
          id="commute-place-label"
          v-model="draft.label"
          type="text"
          class="form-control"
          :maxlength="COMMUTE_PLACE_LABEL_MAX_LENGTH"
          :required="isOther"
          :placeholder="t(`tripLog.places.labelPlaceholder.${draft.kind}`)"
        />
        <p v-if="isOther" class="text-xs text-muted">{{ t('tripLog.places.labelRequired') }}</p>
      </div>

      <div v-if="isOther" class="form-group">
        <ChipGroup
          v-model="draft.purpose"
          :options="purposeOptions"
          :group-label="t('tripLog.places.purposeLabel')"
        />
        <p class="text-xs text-muted">{{ t('tripLog.places.purposeHint') }}</p>
      </div>

      <div class="form-group">
        <span class="text-xs text-muted">{{ t('tripLog.places.mapHint') }}</span>
        <div class="commute-places__map">
          <LMap
            :zoom="16"
            :center="mapCenter"
            :options="MAP_OPTIONS"
            @ready="onMapReady"
            @click="onMapClick"
          >
            <LCircle v-if="pin" :lat-lng="pin" :radius="draft.radiusMeters" />
            <LMarker
              v-if="pin"
              :lat-lng="pin"
              :options="PIN_OPTIONS"
              draggable
              @update:lat-lng="moveTo"
            />
          </LMap>
          <MapAim :map="mapInstance" @place="(lat, lng) => moveTo({ lat, lng })" />
        </div>
      </div>

      <RangeControl
        v-model="draft.radiusMeters"
        icon="location-dot"
        :label="t('tripLog.places.radius')"
        :value-text="radiusText(draft.radiusMeters)"
        :min="COMMUTE_RADIUS.min"
        :max="COMMUTE_RADIUS.max"
        :step="COMMUTE_RADIUS.step"
      />
      <p class="text-xs text-muted">{{ t('tripLog.places.radiusHint') }}</p>

      <SettingsToggle
        v-model="draft.notify"
        input-id="commute-place-notify"
        icon="bell"
        :label="t('tripLog.places.notify')"
        :desc="t('tripLog.places.notifyHint')"
      />

      <template v-if="offersPlugIn">
        <SettingsToggle
          v-model="draft.plugIn"
          input-id="commute-place-plug-in"
          icon="plug"
          :label="t('tripLog.places.plugIn')"
          :desc="t('tripLog.places.plugInHint')"
        />
        <RangeControl
          v-if="draft.plugIn"
          v-model="draft.plugInBelowPercent"
          icon="battery-half"
          :label="t('tripLog.places.plugInBelow')"
          :value-text="percentText(draft.plugInBelowPercent)"
          :min="COMMUTE_PLUG_IN.min"
          :max="COMMUTE_PLUG_IN.max"
          :step="COMMUTE_PLUG_IN.step"
        />
      </template>
    </form>

    <p v-if="store.actionError" class="text-danger text-sm" role="alert">
      {{ errorMessage(store.actionError) }}
    </p>

    <template #footer>
      <!-- Not while the places are unknown: there may be a home already. -->
      <template v-if="!draft">
        <button
          v-if="!hasHome"
          type="button"
          class="btn btn-outline-secondary"
          :disabled="store.loadError !== null"
          @click="add('home')"
        >
          <font-awesome-icon :icon="COMMUTE_PLACE_ICONS.home" />{{ t('tripLog.places.addHome') }}
        </button>
        <button
          type="button"
          class="btn btn-outline-secondary"
          :disabled="store.loadError !== null"
          @click="add('work')"
        >
          <font-awesome-icon :icon="COMMUTE_PLACE_ICONS.work" />{{ t('tripLog.places.addWork') }}
        </button>
        <button
          type="button"
          class="btn btn-outline-secondary"
          :disabled="store.loadError !== null"
          @click="add('other')"
        >
          <font-awesome-icon :icon="COMMUTE_PLACE_ICONS.other" />{{ t('tripLog.places.addOther') }}
        </button>
      </template>
      <template v-else>
        <ConfirmButton
          v-if="draft.id !== undefined"
          class="btn-outline-secondary me-auto"
          :disabled="store.loading"
          icon="trash"
          :label="t('tripLog.places.remove')"
          :confirm-label="t('tripLog.places.confirmRemove')"
          :confirm-hint="t('tripLog.places.removeHint')"
          @confirm="remove"
        />
        <button type="button" class="btn btn-outline-secondary" @click="draft = null">
          {{ t('common.cancel') }}
        </button>
        <button
          type="button"
          class="btn btn-primary"
          :disabled="store.loading || !canSave"
          @click="save"
        >
          {{ t('tripLog.places.save') }}
        </button>
      </template>
    </template>
  </DetailModal>
</template>
