<script setup lang="ts">
import { computed, ref, useId, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import {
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
import { DAY_MONTH, formatDate, formatNumber, formatTime } from '@/utils/format'
import ChipGroup from '@/components/ChipGroup.vue'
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

const manualKind = computed(() => (props.town.kindIsManual ? props.town.kind : null))
const kindOptions = computed((): ChipOption<TownVisitKind>[] => [
  { value: 'visit', label: t('world.town.visit') },
  { value: 'passage', label: t('world.town.passage') },
])

// The kind goes along with the note and the note with the kind: the server keeps both in one go.
function setKind(kind: TownVisitKind | null) {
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

const facts = computed(() => [
  {
    label: props.town.kind === 'visit' ? t('world.town.firstVisit') : t('world.town.firstPassed'),
    value: day(props.town.firstOn),
  },
  { label: t('world.town.last'), value: day(props.town.lastOn) },
  ...(props.town.kind === 'visit'
    ? [{ label: t('world.town.visits'), value: formatNumber(props.town.visits, 0, true) }]
    : []),
  { label: t('world.town.days'), value: formatNumber(props.town.days, 0, true) },
  { label: t('world.town.areas'), value: formatNumber(props.town.areaCount, 0, true) },
])
</script>

<template>
  <article class="town-detail" :aria-busy="saving">
    <header class="town-detail__header">
      <div class="town-detail__names">
        <h2 class="town-detail__name">{{ town.name }}</h2>
        <p class="text-muted">{{ whereabouts(town) }}</p>
      </div>
      <TownStamp class="town-detail__stamp" :town="town" />
    </header>

    <dl class="town-detail__facts">
      <div v-for="fact in facts" :key="fact.label">
        <dt>{{ fact.label }}</dt>
        <dd>{{ fact.value }}</dd>
      </div>
    </dl>

    <TownMap :town="town" :areas="areas" :grid-latitude="gridLatitude" />

    <section class="town-detail__part">
      <h3 class="town-detail__heading">{{ t('world.town.kind') }}</h3>
      <ChipGroup
        :model-value="manualKind"
        :options="kindOptions"
        :group-label="t('world.town.kind')"
        :disabled="readOnly"
        deselectable
        @update:model-value="setKind"
      />
      <p class="text-xs text-muted">
        {{
          town.kindIsManual
            ? t('world.town.kindManual')
            : t('world.town.kindAutomatic', {
                kind: t(`world.town.${town.kind}`),
              })
        }}
      </p>
    </section>

    <section class="town-detail__part">
      <label class="town-detail__heading" :for="`${id}-note`">{{ t('world.town.note') }}</label>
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

    <section v-if="collections.length > 0" class="town-detail__part">
      <h3 class="town-detail__heading">{{ t('world.collections.title') }}</h3>
      <div class="toggle-chip-group" role="group" :aria-label="t('world.collections.title')">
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
    </section>

    <p v-if="failure" class="text-sm text-danger" role="alert">{{ errorMessage(failure) }}</p>

    <section class="town-detail__part">
      <h3 class="town-detail__heading">{{ t('world.town.trips') }}</h3>
      <ul class="town-detail__trips">
        <li v-for="trip in town.trips" :key="trip.id">
          <RouterLink
            class="town-detail__trip"
            :to="{ name: 'map', query: { trip: trip.id, at: trip.startedAt } }"
          >
            <span
              >{{ formatDate(trip.startedAt, DAY_MONTH) }}, {{ formatTime(trip.startedAt) }}</span
            >
            <span>{{ units.format('distance', trip.distanceKm) }}</span>
          </RouterLink>
        </li>
      </ul>
    </section>
  </article>
</template>
