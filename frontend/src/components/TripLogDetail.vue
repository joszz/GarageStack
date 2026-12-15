<script setup lang="ts">
import { computed, ref, toRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import {
  TRIP_NOTES_MAX_LENGTH,
  TRIP_PURPOSES,
  type TripLogEntry,
  type TripPurpose,
} from '@/services/tripLogApi'
import type { CommutePlace } from '@/services/commutePlacesApi'
import type { TripPoint, VehicleType } from '@/services/vehicleApi'
import { formatDate, formatNumber, formatTime } from '@/utils/format'
import { formatTripDuration } from '@/utils/tripRows'
import { hvBatteryReading } from '@/utils/energy'
import {
  loggedDistanceKm,
  odometerDistanceKm,
  PURPOSE_BADGE_CLASSES,
  PURPOSE_ICONS,
} from '@/utils/tripLog'
import { COMMUTE_PLACE_ICONS } from '@/utils/commutePlaces'
import type { ChipOption } from '@/utils/chips'
import { useUnits } from '@/composables/useUnits'
import { useTripEnds } from '@/composables/useTripEnds'
import { useTripSpeedChart } from '@/composables/useTripSpeedChart'
import ChipGroup from './ChipGroup.vue'
import StatsChartCard from './StatsChartCard.vue'
import TripRouteMap from './TripRouteMap.vue'
import { useConnection } from '@/composables/useConnection'

const props = defineProps<{
  entry: TripLogEntry
  vehicleType: VehicleType
  hvBatteryCapacityKwh: number | null
  /** The route's fixes, for the map and the speed chart; null while loading or unavailable. */
  routePoints: readonly TripPoint[] | null
  routeLoading: boolean
  /** Why the route could not be loaded, already translated. */
  routeError: string | null
  /** False when place names are switched off: the ends then read as coordinates. */
  placesShown: boolean
  /** True while addresses are being looked up, so a missing one shows a placeholder. */
  placesResolving: boolean
  saving: boolean
  /** Home and work, to mark the ends that are at one of them. */
  commutePlaces: readonly CommutePlace[]
  /** A saved trip follows this one, so it can be joined with it. */
  canJoinNext: boolean
}>()

const emit = defineEmits<{
  (e: 'save', purpose: TripPurpose | null, notes: string | null): void
  /** One of the trip's ends, to set as home or work. */
  (e: 'pickPlace', latitude: number, longitude: number): void
  (e: 'setHidden', hidden: boolean): void
  /** Asks to join with the trip after it; the page confirms, since it cannot be undone. */
  (e: 'joinNext'): void
}>()

const { t } = useI18n()
// Without the server a trip is only read: its purpose and notes show but cannot change, and the
// actions that change it are not offered.
const connection = useConnection()
const readOnly = computed(() => props.saving || !connection.reachable)
const units = useUnits()

const { from, to } = useTripEnds({
  entry: toRef(props, 'entry'),
  placesShown: toRef(props, 'placesShown'),
  placesResolving: toRef(props, 'placesResolving'),
  commutePlaces: toRef(props, 'commutePlaces'),
})

const dateLabel = computed(() =>
  formatDate(props.entry.startedAt, {
    weekday: 'long',
    day: 'numeric',
    month: 'long',
    year: 'numeric',
  }),
)

const timeLabel = computed(
  () => `${formatTime(props.entry.startedAt)} - ${formatTime(props.entry.endedAt)}`,
)

const durationLabel = computed(() =>
  formatTripDuration(props.entry.startedAt, props.entry.endedAt, t),
)

const purposeKey = computed(() => props.entry.purpose ?? 'unclassified')

// The odometer at either end, which the tax log records; the list leaves it to this detail.
const odometerLabel = computed(() => {
  const start = units.value.measure('distance', props.entry.odometerStartKm)
  const finish = units.value.measure('distance', props.entry.odometerEndKm)
  return start && finish ? `${start.value} - ${finish.value}` : null
})

const batteryReadings = computed(() => {
  const entry = props.entry
  const start = hvBatteryReading(
    {
      evSocPercent: entry.batteryStartSocPercent,
      hvSocKwh: entry.batteryStartHvSocKwh,
      hvTotalCapacityKwh: entry.batteryStartHvTotalCapacityKwh,
    },
    props.vehicleType,
    props.hvBatteryCapacityKwh,
  )
  const arrival = hvBatteryReading(
    {
      evSocPercent: entry.batteryEndSocPercent,
      hvSocKwh: entry.batteryEndHvSocKwh,
      hvTotalCapacityKwh: entry.batteryEndHvTotalCapacityKwh,
    },
    props.vehicleType,
    props.hvBatteryCapacityKwh,
  )
  const consumedKwh =
    start.storedKwh !== null && arrival.storedKwh !== null
      ? start.storedKwh - arrival.storedKwh
      : null
  if (consumedKwh === null) return null

  const chargeLevel =
    start.socPercent !== null && arrival.socPercent !== null
      ? `${formatNumber(start.socPercent, 0)}% → ${formatNumber(arrival.socPercent, 0)}% · ${
          start.socPercent >= arrival.socPercent
            ? t('tripLog.detail.percentageUsed', {
                percent: formatNumber(start.socPercent - arrival.socPercent, 0),
              })
            : t('tripLog.detail.percentageGained', {
                percent: formatNumber(arrival.socPercent - start.socPercent, 0),
              })
        }`
      : null
  return {
    consumed: `${formatNumber(consumedKwh)} ${t('common.kwh')}`,
    chargeLevel,
  }
})

const figures = computed(() => [
  {
    key: 'distance',
    icon: 'road',
    label: t('tripLog.detail.distance'),
    measure: units.value.measure('distance', loggedDistanceKm(props.entry)),
    title:
      odometerDistanceKm(props.entry) !== null
        ? t('tripLog.distanceFromOdometer')
        : t('tripLog.distanceFromGps'),
    note: odometerLabel.value,
  },
  {
    key: 'duration',
    icon: 'clock',
    label: t('tripLog.detail.duration'),
    measure: { value: durationLabel.value, unit: '' },
    title: undefined,
    note: null,
  },
  {
    key: 'avgSpeed',
    icon: 'gauge',
    label: t('tripLog.detail.averageSpeed'),
    measure: units.value.measure('speed', props.entry.avgMovingSpeedKmh, { decimals: 0 }),
    title: t('tripLog.detail.averageSpeedHint'),
    note: null,
  },
  {
    key: 'topSpeed',
    icon: 'gauge-high',
    label: t('tripLog.detail.topSpeed'),
    measure: units.value.measure('speed', props.entry.maxSpeedKmh, { decimals: 0 }),
    title: undefined,
    note: null,
  },
])

const speedChart = useTripSpeedChart(toRef(props, 'routePoints'))

// The field is edited locally and sent when it loses focus, rather than on every keystroke.
const notesDraft = ref(props.entry.notes ?? '')
watch(
  () => [props.entry.id, props.entry.notes] as const,
  ([, notes]) => {
    notesDraft.value = notes ?? ''
  },
)

function normalizedNotes(): string | null {
  const trimmed = notesDraft.value.trim()
  return trimmed === '' ? null : trimmed
}

// Each purpose's modifier class sets its own chip colour (tripLog.css).
const purposeOptions = computed((): ChipOption<TripPurpose>[] =>
  TRIP_PURPOSES.map((purpose) => ({
    value: purpose,
    label: t(`tripLog.purpose.${purpose}`),
    icon: PURPOSE_ICONS[purpose],
    class: `trip-log-purpose trip-log-purpose--${purpose}`,
  })),
)

// Choosing the purpose a trip already has clears it again, back to unclassified.
function choosePurpose(purpose: TripPurpose | null) {
  emit('save', purpose, props.entry.notes)
}

function saveNotes() {
  const notes = normalizedNotes()
  if (notes === props.entry.notes) return
  emit('save', props.entry.purpose, notes)
}

const notesId = computed(() => `trip-log-notes-${props.entry.id}`)
</script>

<template>
  <article
    class="trip-log-detail"
    :class="{ 'trip-log-detail--saving': saving, 'trip-log-detail--hidden': entry.isHidden }"
  >
    <header class="trip-log-detail__header">
      <h2 class="trip-log-detail__title">{{ dateLabel }}</h2>
      <div class="trip-log-detail__status">
        <span class="trip-log-detail__time text-sm text-muted">{{ timeLabel }}</span>
        <span
          v-if="routePoints?.some((point) => point.source === 'phone')"
          class="trip-log-detail__mark text-xs text-muted"
        >
          <font-awesome-icon icon="route" />{{ t('dawarich.fused') }}
        </span>
        <span class="trip-log-detail__badge" :class="PURPOSE_BADGE_CLASSES[purposeKey]">
          <font-awesome-icon :icon="PURPOSE_ICONS[purposeKey]" />{{
            t(`tripLog.purpose.${purposeKey}`)
          }}
        </span>
        <span v-if="entry.purposeIsAutomatic" class="trip-log-detail__mark text-xs text-muted">
          <font-awesome-icon icon="wand-magic-sparkles" />{{ t('tripLog.places.automaticHint') }}
        </span>
        <span
          v-if="entry.isEdited"
          class="trip-log-detail__mark trip-log-detail__edited text-xs text-muted"
        >
          <font-awesome-icon icon="pen-to-square" />{{ t('tripLog.editedHint') }}
        </span>
      </div>
    </header>

    <div class="trip-log-detail__ends">
      <template v-for="end in [from, to]" :key="end === from ? 'from' : 'to'">
        <span
          v-if="end.pending"
          class="skeleton skeleton--text skeleton--text-md"
          :aria-label="t('tripLog.resolvingPlaces')"
        />
        <button
          v-else
          type="button"
          class="trip-log-detail__place"
          :class="end === from ? 'trip-log-detail__place--start' : 'trip-log-detail__place--end'"
          :disabled="!connection.reachable"
          :title="t('tripLog.places.useEnd', { place: end.label })"
          :aria-label="t('tripLog.places.useEnd', { place: end.label })"
          @click="emit('pickPlace', end.lat, end.lng)"
        >
          <font-awesome-icon
            v-if="end.commutePlace"
            :icon="COMMUTE_PLACE_ICONS[end.commutePlace.kind]"
            class="trip-log-detail__place-icon"
          />{{ end.label }}
        </button>
      </template>
    </div>

    <TripRouteMap
      :key="entry.id"
      :points="routePoints"
      :loading="routeLoading"
      :start="[entry.startLatitude, entry.startLongitude]"
      :end="[entry.endLatitude, entry.endLongitude]"
      :trip-id="entry.id"
      :started-at="entry.startedAt"
      :link-to-map="!entry.isHidden"
    />
    <p v-if="routeError" class="text-xs text-muted" role="status">
      {{ t('tripLog.detail.routeUnavailable') }}
    </p>

    <dl class="trip-log-detail__figures">
      <div
        v-for="figure in figures"
        :key="figure.key"
        class="trip-log-detail__figure"
        :title="figure.title"
      >
        <dt class="trip-log-detail__figure-label">
          <font-awesome-icon :icon="figure.icon" aria-hidden="true" />{{ figure.label }}
        </dt>
        <dd class="trip-log-detail__figure-value">
          {{ figure.measure?.value ?? '-'
          }}<span v-if="figure.measure?.unit" class="trip-log-detail__figure-unit">
            {{ figure.measure.unit }}</span
          >
        </dd>
        <dd
          v-if="figure.note"
          class="trip-log-detail__figure-note text-xs text-muted"
          :title="t('tripLog.odometer')"
        >
          <font-awesome-icon icon="gauge" aria-hidden="true" /> {{ figure.note }}
        </dd>
      </div>
    </dl>

    <section
      v-if="batteryReadings"
      class="trip-log-detail__battery"
      :aria-label="t('tripLog.detail.consumed')"
    >
      <h3 class="trip-log-detail__battery-label">
        <font-awesome-icon icon="bolt" aria-hidden="true" />{{ t('tripLog.detail.consumed') }}
      </h3>
      <div class="trip-log-detail__battery-consumption">
        <strong>{{ batteryReadings.consumed }}</strong>
      </div>
      <p
        v-if="batteryReadings.chargeLevel"
        class="trip-log-detail__battery-charge text-xs text-muted"
      >
        {{ t('tripLog.detail.chargeLevel') }}: {{ batteryReadings.chargeLevel }}
      </p>
    </section>

    <StatsChartCard
      v-if="speedChart"
      class="trip-log-detail__chart"
      :title="t('tripLog.detail.speedChart')"
      icon="chart-line"
      type="line"
      :data="speedChart.data"
      :options="speedChart.options"
      :show-info="false"
    />

    <section class="trip-log-detail__classify" :aria-label="t('tripLog.purposeLabel')">
      <ChipGroup
        class="trip-log-detail__purpose"
        :options="purposeOptions"
        :model-value="entry.purpose"
        :group-label="t('tripLog.purposeLabel')"
        :disabled="readOnly"
        deselectable
        @update:model-value="choosePurpose"
      />

      <label :for="notesId" class="text-xs text-muted">{{ t('tripLog.notesLabel') }}</label>
      <input
        :id="notesId"
        v-model="notesDraft"
        type="text"
        class="trip-log-detail__notes"
        :maxlength="TRIP_NOTES_MAX_LENGTH"
        :placeholder="t('tripLog.notesPlaceholder')"
        :disabled="readOnly"
        @change="saveNotes"
        @keydown.enter="($event.target as HTMLInputElement).blur()"
      />
    </section>

    <!-- Editing the route and opening it on the map are buttons on the route preview. -->
    <div v-if="connection.reachable" class="trip-log-detail__actions">
      <button
        v-if="canJoinNext"
        type="button"
        class="btn btn-outline-secondary btn-sm"
        :disabled="saving"
        :title="t('tripLog.joinNextHint')"
        @click="emit('joinNext')"
      >
        <font-awesome-icon icon="link" />{{ t('tripLog.joinNext') }}
      </button>
      <button
        type="button"
        class="btn btn-outline-secondary btn-sm trip-log-detail__hide"
        :disabled="saving"
        :title="entry.isHidden ? undefined : t('tripLog.hideHint')"
        @click="emit('setHidden', !entry.isHidden)"
      >
        <font-awesome-icon :icon="entry.isHidden ? 'eye' : 'eye-slash'" />{{
          entry.isHidden ? t('tripLog.show') : t('tripLog.hide')
        }}
      </button>
    </div>
  </article>
</template>
