<script setup lang="ts">
import { computed, ref, toRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import {
  TRIP_NOTES_MAX_LENGTH,
  TRIP_PURPOSES,
  type ElevationReading,
  type TripLogEntry,
  type TripPurpose,
} from '@/services/tripLogApi'
import type { CommutePlace } from '@/services/commutePlacesApi'
import type { VehicleDriver } from '@/services/driversApi'
import { asksWhoDrove } from '@/utils/drivers'
import type { TripPoint } from '@/services/vehicleApi'
import { formatDate, formatNumber, formatTime } from '@/utils/format'
import { formatTripDuration } from '@/utils/tripRows'
import { hvBatteryReading } from '@/utils/energy'
import {
  loggedDistanceKm,
  odometerDistanceKm,
  PURPOSE_BADGE_CLASSES,
  PURPOSE_ICONS,
  tripFuel,
} from '@/utils/tripLog'
import { useVehicleStore } from '@/stores/vehicle'
import { COMMUTE_PLACE_ICONS } from '@/utils/commutePlaces'
import type { ChipOption } from '@/utils/chips'
import type { DetailFigure } from '@/utils/detailFigures'
import { useUnits } from '@/composables/useUnits'
import { useTripEnds } from '@/composables/useTripEnds'
import { useTripSpeedChart } from '@/composables/useTripSpeedChart'
import { useTripElevationChart } from '@/composables/useTripElevationChart'
import ChipGroup from './ChipGroup.vue'
import StatsChartCard from './StatsChartCard.vue'
import TripRouteMap from './TripRouteMap.vue'
import DetailFigureList from './DetailFigureList.vue'
import { useConnection } from '@/composables/useConnection'

const props = defineProps<{
  entry: TripLogEntry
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
  /** The heights the car reported during the trip; empty when it reported none. */
  elevation?: readonly ElevationReading[]
  /** The car's drivers, to say who drove; the choice is left out while there are none. */
  drivers?: readonly VehicleDriver[]
}>()

const emit = defineEmits<{
  (e: 'save', purpose: TripPurpose | null, notes: string | null): void
  /** One of the trip's ends, to set as home or work. */
  (e: 'pickPlace', latitude: number, longitude: number): void
  /** Who drove it; null hands it back to the phones on board. */
  (e: 'setDriver', driverId: number | null): void
}>()

const { t } = useI18n()
// Without the server a trip is only read: its purpose and notes show but cannot change.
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

// The odometer at either end, which the log records; the list leaves it to this detail. Thousands
// are grouped, as on every other odometer, but the decimal stays: a short trip needs it.
const odometerLabel = computed(() => {
  const start = units.value.measure('distance', props.entry.odometerStartKm, { grouped: true })
  const finish = units.value.measure('distance', props.entry.odometerEndKm, { grouped: true })
  return start && finish ? `${start.value} - ${finish.value}` : null
})

const vehicleStore = useVehicleStore()
// Only a plain hybrid's counter holds fuel; on another car the trip shows no fuel at all.
const fuel = computed(() => tripFuel(props.entry, vehicleStore.effectiveVehicleType))

// The battery at either end of the trip, by the same rule as the dashboard's battery card: a
// plain hybrid, or a plug-in hybrid whose capacity is not known, has no kWh to show.
function batteryAt(socPercent: number | null, kwh: number | null, capacityKwh: number | null) {
  return hvBatteryReading(
    { evSocPercent: socPercent, hvSocKwh: kwh, hvTotalCapacityKwh: capacityKwh },
    vehicleStore.effectiveVehicleType,
    vehicleStore.hvBatteryCapacityKwh,
  )
}

// The level before and after, and how much of it the trip used or gained.
function chargeLevelLabel(startPercent: number, endPercent: number): string {
  const change = formatNumber(Math.abs(startPercent - endPercent), 0)
  const verdict =
    startPercent >= endPercent
      ? t('tripLog.detail.percentageUsed', { percent: change })
      : t('tripLog.detail.percentageGained', { percent: change })
  return `${formatNumber(startPercent, 0)}% → ${formatNumber(endPercent, 0)}% · ${verdict}`
}

const batteryFigures = computed((): DetailFigure[] => {
  const entry = props.entry
  const start = batteryAt(
    entry.batteryStartSocPercent,
    entry.batteryStartHvSocKwh,
    entry.batteryStartHvTotalCapacityKwh,
  )
  const arrival = batteryAt(
    entry.batteryEndSocPercent,
    entry.batteryEndHvSocKwh,
    entry.batteryEndHvTotalCapacityKwh,
  )
  if (start.storedKwh === null || arrival.storedKwh === null) return []

  // A trip can end with more in the battery than it started with (downhill, or a hybrid's engine
  // charging it), which reads as gained, as the charge level below says, not as a negative use.
  const used = start.storedKwh - arrival.storedKwh
  return [
    {
      key: 'consumed',
      icon: 'bolt',
      label: used >= 0 ? t('tripLog.detail.consumed') : t('tripLog.detail.gained'),
      measure: { value: formatNumber(Math.abs(used)), unit: t('common.kwh') },
      note:
        start.socPercent !== null && arrival.socPercent !== null
          ? {
              icon: 'battery-half',
              text: chargeLevelLabel(start.socPercent, arrival.socPercent),
              title: t('tripLog.detail.chargeLevel'),
            }
          : null,
    },
  ]
})

const fuelFigures = computed((): DetailFigure[] =>
  fuel.value
    ? [
        {
          key: 'fuel',
          icon: 'gas-pump',
          label: t('tripLog.detail.fuelUsed'),
          measure: units.value.measure('volume', fuel.value.litres, { decimals: 2 }),
          title: t('tripLog.detail.fuelUsedHint'),
        },
        {
          key: 'consumption',
          icon: 'leaf',
          label: t('tripLog.detail.consumption'),
          measure: units.value.measure('fuelConsumption', fuel.value.litresPer100Km),
          title: t('tripLog.detail.consumptionHint'),
        },
      ]
    : [],
)

const figures = computed((): DetailFigure[] => [
  {
    key: 'distance',
    icon: 'road',
    label: t('tripLog.detail.distance'),
    measure: units.value.measure('distance', loggedDistanceKm(props.entry)),
    title:
      odometerDistanceKm(props.entry) !== null
        ? t('tripLog.distanceFromOdometer')
        : t('tripLog.distanceFromGps'),
    note: odometerLabel.value
      ? { icon: 'gauge', text: odometerLabel.value, title: t('tripLog.odometer') }
      : null,
  },
  {
    key: 'duration',
    icon: 'clock',
    label: t('tripLog.detail.duration'),
    measure: { value: durationLabel.value, unit: '' },
  },
  {
    key: 'avgSpeed',
    icon: 'gauge',
    label: t('tripLog.detail.averageSpeed'),
    measure: units.value.measure('speed', props.entry.avgMovingSpeedKmh, { decimals: 0 }),
    title: t('tripLog.detail.averageSpeedHint'),
  },
  {
    key: 'topSpeed',
    icon: 'gauge-high',
    label: t('tripLog.detail.topSpeed'),
    measure: units.value.measure('speed', props.entry.maxSpeedKmh, { decimals: 0 }),
  },
  ...fuelFigures.value,
  ...batteryFigures.value,
])

const speedChart = useTripSpeedChart(toRef(props, 'routePoints'))
const elevationChart = useTripElevationChart(computed(() => props.elevation ?? []))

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

const driverOptions = computed((): ChipOption<number>[] =>
  (props.drivers ?? []).map((driver) => ({
    value: driver.id,
    label: driver.name,
    icon: 'user',
    class: 'trip-log-driver',
  })),
)
// Two drivers' phones went along and nobody said which of them drove.
const asksDriver = computed(() => asksWhoDrove(props.entry))

function saveNotes() {
  const notes = normalizedNotes()
  if (notes === props.entry.notes) return
  emit('save', props.entry.purpose, notes)
}

const notesId = computed(() => `trip-log-notes-${props.entry.id}`)
</script>

<template>
  <article
    class="list-detail-item trip-log-detail"
    :class="{ 'trip-log-detail--saving': saving, 'trip-log-detail--hidden': entry.isHidden }"
  >
    <header class="list-detail-item__header">
      <h2 class="list-detail-item__title">{{ dateLabel }}</h2>
      <div class="list-detail-item__status">
        <span class="list-detail-item__time text-sm text-muted">{{ timeLabel }}</span>
        <span
          v-if="routePoints?.some((point) => point.source === 'phone')"
          class="list-detail-item__mark text-xs text-muted"
        >
          <font-awesome-icon icon="route" />{{ t('dawarich.fused') }}
        </span>
        <span
          class="list-detail-item__badge trip-log-detail__badge"
          :class="PURPOSE_BADGE_CLASSES[purposeKey]"
        >
          <font-awesome-icon :icon="PURPOSE_ICONS[purposeKey]" />{{
            t(`tripLog.purpose.${purposeKey}`)
          }}
        </span>
        <span v-if="entry.purposeIsAutomatic" class="list-detail-item__mark text-xs text-muted">
          <font-awesome-icon icon="wand-magic-sparkles" />{{ t('tripLog.places.automaticHint') }}
        </span>
        <span
          v-if="entry.isUnseen"
          class="list-detail-item__mark trip-log-detail__unseen text-xs text-muted"
        >
          <font-awesome-icon icon="eye-slash" />{{ t('tripLog.unseenHint') }}
        </span>
        <span
          v-if="entry.isEdited"
          class="list-detail-item__mark trip-log-detail__edited text-xs text-muted"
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
          role="img"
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

    <DetailFigureList :figures="figures" />

    <StatsChartCard
      v-if="speedChart"
      class="list-detail-item__chart"
      :title="t('tripLog.detail.speedChart')"
      icon="chart-line"
      type="line"
      :data="speedChart.data"
      :options="speedChart.options"
      :show-info="false"
    />

    <StatsChartCard
      v-if="elevationChart"
      class="list-detail-item__chart"
      :title="t('tripLog.detail.elevationChart')"
      icon="mountain"
      type="line"
      :data="elevationChart.data"
      :options="elevationChart.options"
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

      <template v-if="driverOptions.length > 0">
        <span class="text-xs text-muted">{{ t('tripLog.driver.label') }}</span>
        <ChipGroup
          class="trip-log-detail__driver"
          :options="driverOptions"
          :model-value="entry.driverId ?? null"
          :group-label="t('tripLog.driver.label')"
          :disabled="readOnly"
          deselectable
          @update:model-value="emit('setDriver', $event)"
        />
        <p v-if="asksDriver" class="text-xs trip-log-detail__ask-driver" role="status">
          <font-awesome-icon icon="circle-question" />{{ t('tripLog.driver.ask') }}
        </p>
        <p v-else-if="entry.driverIsAutomatic" class="text-xs text-muted">
          <font-awesome-icon icon="mobile-screen" />{{ t('tripLog.driver.automaticHint') }}
        </p>
      </template>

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
  </article>
</template>
