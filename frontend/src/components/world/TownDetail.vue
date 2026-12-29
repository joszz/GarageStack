<script setup lang="ts">
import { computed, nextTick, ref, useId, useTemplateRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import {
  WORLD_COLLECTION_NAME_MAX_LENGTH,
  WORLD_NOTE_MAX_LENGTH,
  worldApi,
  type TownVisitKind,
  type WorldArea,
  type WorldCollection,
  type WorldTown,
} from '@/services/worldApi'
import { useConnection } from '@/composables/useConnection'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { useSaveQueue } from '@/composables/useSaveQueue'
import { useUnits } from '@/composables/useUnits'
import { useWorldText } from '@/composables/useWorldText'
import type { ChipOption } from '@/utils/chips'
import type { DetailFigure } from '@/utils/detailFigures'
import { DAY_MONTH, formatDate, formatNumber, formatTime } from '@/utils/format'
import ChipGroup from '@/components/ChipGroup.vue'
import DetailFigureList from '@/components/DetailFigureList.vue'
import TownMap from './TownMap.vue'
import TownStamp from './TownStamp.vue'
import WorldPhotoField from './WorldPhotoField.vue'

// A town from the passport: when the car was there and how much of it it has seen, and what the
// driver made of it. Every change is saved at once; the page then reads the town again.
const props = defineProps<{
  vin: string
  town: WorldTown
  areas: readonly WorldArea[]
  gridLatitude: number
  collections: readonly WorldCollection[]
  /** Reads the page again after a change; done once it shows. */
  reload: () => Promise<unknown>
}>()

const { t } = useI18n()
const id = useId()
const units = useUnits()
const connection = useConnection()
const errorMessage = useErrorMessage()
const { day, whereabouts } = useWorldText()

const { save, failure, saving } = useSaveQueue(() => props.reload())
const readOnly = computed(() => !connection.reachable)

const note = ref('')
// The text alone: a new object for the same town, as every reading of the page brings, must not wipe
// what is being typed. Another town is another component (the parent keys it).
watch(
  () => props.town.note,
  (saved) => {
    note.value = saved ?? ''
  },
  { immediate: true },
)

type KindChoice = TownVisitKind | 'automatic'
const manualKind = computed(() => (props.town.kindIsManual ? props.town.kind : null))
const kindOptions = computed((): ChipOption<KindChoice>[] => [
  { value: 'automatic', label: t('world.town.automatic') },
  { value: 'visit', label: t('world.town.visit') },
  { value: 'passage', label: t('world.town.passage') },
])

// The kind goes along with the note and the note with the kind: the server keeps both in one go.
function setKind(choice: KindChoice) {
  const kind = choice === 'automatic' ? null : choice
  void save(() => worldApi.setTown(props.vin, props.town.id, kind, props.town.note))
}
function saveNote() {
  const text = note.value.trim() || null
  if (text === props.town.note) return
  void save(() => worldApi.setTown(props.vin, props.town.id, manualKind.value, text))
}

const isIn = (collection: WorldCollection) => collection.townIds.includes(props.town.id)
function toggle({ id: collectionId }: WorldCollection) {
  const add = !props.collections.some((c) => c.id === collectionId && isIn(c))
  void save(async () => {
    // As it is by now, with the towns just added to it.
    const collection = props.collections.find((c) => c.id === collectionId)
    if (!collection) return
    const others = collection.townIds.filter((town) => town !== props.town.id)
    await worldApi.setCollection(
      props.vin,
      collectionId,
      collection.name,
      add ? [...others, props.town.id] : others,
    )
  })
}

// A collection starts with the town it was thought of at.
const naming = ref(false)
const nameField = useTemplateRef<HTMLInputElement>('nameField')
const nameButton = useTemplateRef<HTMLButtonElement>('nameButton')
// The form takes the place of the button and back, so the focus goes along.
watch(naming, async (now) => {
  await nextTick()
  const next = now ? nameField.value : nameButton.value
  next?.focus()
})
const collectionName = ref('')
async function addCollection() {
  const name = collectionName.value.trim()
  if (!name) return
  if (!(await save(() => worldApi.addCollection(props.vin, name, [props.town.id])))) return
  naming.value = false
  collectionName.value = ''
}

const figures = computed((): DetailFigure[] => {
  const { town } = props
  const plain = (value: string) => ({ value, unit: '' })
  const visited = town.kind === 'visit'
  return [
    {
      key: 'first',
      icon: 'calendar-days',
      label: visited ? t('world.town.firstVisit') : t('world.town.firstPassed'),
      measure: plain(day(town.firstOn)),
    },
    {
      key: 'last',
      icon: 'clock-rotate-left',
      label: t('world.town.last'),
      measure: plain(day(town.lastOn)),
    },
    {
      key: 'times',
      icon: 'location-dot',
      label: visited ? t('world.town.visits') : t('world.town.days'),
      measure: plain(formatNumber(visited ? town.visits : town.days, 0, true)),
    },
    {
      key: 'areas',
      icon: 'map',
      label: t('world.town.areas'),
      measure: plain(formatNumber(town.areaCount, 0, true)),
    },
  ]
})

// The last few trips: a town on the way to work has hundreds.
const FEW_TRIPS = 3
const allTrips = ref(false)
const trips = computed(() =>
  allTrips.value ? props.town.trips : props.town.trips.slice(0, FEW_TRIPS),
)
</script>

<template>
  <article class="list-detail-item town-detail" :aria-busy="saving">
    <header class="town-detail__header">
      <div class="town-detail__names">
        <h2 class="town-detail__name">{{ town.name }}</h2>
        <p class="text-muted">{{ whereabouts(town) }}</p>
      </div>
      <TownStamp class="town-detail__stamp" :town="town" />
    </header>

    <TownMap :town="town" :areas="areas" :grid-latitude="gridLatitude" />

    <DetailFigureList :figures="figures" />

    <section class="town-detail__part">
      <h3 class="card-title">
        <font-awesome-icon icon="route" aria-hidden="true" />{{ t('world.town.lastTrips') }}
      </h3>
      <ul class="list-detail__list">
        <li v-for="trip in trips" :key="trip.id" class="list-row">
          <RouterLink
            class="list-row__select town-detail__trip"
            :to="{ name: 'map', query: { trip: trip.id, at: trip.startedAt } }"
          >
            <span class="list-row__when">
              <span class="list-row__date">{{ formatDate(trip.startedAt, DAY_MONTH) }}</span>
              <span class="text-xs text-muted">{{ formatTime(trip.startedAt) }}</span>
            </span>
            <span class="list-row__value">{{ units.format('distance', trip.distanceKm) }}</span>
            <font-awesome-icon icon="chevron-right" class="list-row__chevron" aria-hidden="true" />
          </RouterLink>
        </li>
      </ul>
      <button
        v-if="town.trips.length > FEW_TRIPS"
        type="button"
        class="btn btn-outline-secondary btn-sm"
        :aria-expanded="allTrips"
        @click="allTrips = !allTrips"
      >
        {{ allTrips ? t('world.fewer') : t('world.town.moreTrips') }}
      </button>
    </section>

    <section class="town-detail__part">
      <h3 class="card-title">
        <font-awesome-icon icon="note-sticky" aria-hidden="true" />
        <label :for="`${id}-note`">{{ t('world.town.note') }}</label>
      </h3>
      <textarea
        :id="`${id}-note`"
        v-model="note"
        class="form-control"
        rows="2"
        :maxlength="WORLD_NOTE_MAX_LENGTH"
        :placeholder="t('world.town.notePlaceholder')"
        :disabled="readOnly"
        @change="saveNote"
      />
      <WorldPhotoField
        :url="town.photoId === null ? null : worldApi.photoUrl(vin, town.photoId)"
        :alt="t('world.photo.of', { place: town.name })"
        :disabled="readOnly"
        :pick="(photo) => save(() => worldApi.setTownPhoto(vin, town.id, photo))"
        @remove="save(() => worldApi.removeTownPhoto(vin, town.id))"
      />
    </section>

    <section class="town-detail__part">
      <h3 class="card-title">
        <font-awesome-icon icon="location-dot" aria-hidden="true" />{{ t('world.town.kind') }}
      </h3>
      <ChipGroup
        class="toggle-chip-group--segmented world-choice"
        :model-value="manualKind ?? 'automatic'"
        :options="kindOptions"
        :group-label="t('world.town.kind')"
        :disabled="readOnly"
        @update:model-value="setKind"
      />
      <p class="text-xs text-muted">
        {{
          town.kindIsManual
            ? t('world.town.kindManual')
            : t('world.town.kindAutomatic', { kind: t(`world.town.${town.kind}`) })
        }}
      </p>
    </section>

    <section class="town-detail__part">
      <h3 class="card-title">
        <font-awesome-icon icon="folder-open" aria-hidden="true" />{{
          t('world.collections.title')
        }}
      </h3>
      <div
        v-if="collections.length > 0"
        class="toggle-chip-group"
        role="group"
        :aria-label="t('world.collections.title')"
      >
        <button
          v-for="collection in collections"
          :key="collection.id"
          type="button"
          class="toggle-chip"
          :class="{ 'toggle-chip--active': isIn(collection) }"
          :aria-pressed="isIn(collection)"
          :disabled="readOnly"
          @click="toggle(collection)"
        >
          <font-awesome-icon :icon="isIn(collection) ? 'check' : 'plus'" aria-hidden="true" />
          <span>{{ collection.name }}</span>
        </button>
      </div>
      <form v-if="naming" class="town-detail__form" @submit.prevent="addCollection">
        <input
          ref="nameField"
          v-model="collectionName"
          type="text"
          class="form-control"
          :aria-label="t('world.collections.name')"
          :maxlength="WORLD_COLLECTION_NAME_MAX_LENGTH"
          :placeholder="t('world.collections.namePlaceholder')"
          :disabled="saving"
        />
        <button type="submit" class="btn btn-primary" :disabled="saving || !collectionName.trim()">
          {{ t('world.collections.save') }}
        </button>
        <button type="button" class="btn btn-outline-secondary" @click="naming = false">
          {{ t('common.cancel') }}
        </button>
      </form>
      <button
        v-else
        type="button"
        class="btn btn-outline-secondary btn-sm"
        ref="nameButton"
        :disabled="readOnly"
        @click="naming = true"
      >
        <font-awesome-icon icon="plus" />{{ t('world.collections.new') }}
      </button>
    </section>

    <p v-if="failure" class="text-sm text-danger" role="alert">{{ errorMessage(failure) }}</p>
  </article>
</template>
