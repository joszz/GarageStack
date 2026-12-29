<script setup lang="ts">
import { computed, ref, useId, useTemplateRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import {
  WORLD_COLLECTION_NAME_MAX_LENGTH,
  worldApi,
  type WorldTown,
  type WorldView,
} from '@/services/worldApi'
import { useConnection } from '@/composables/useConnection'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { useInfiniteScroll } from '@/composables/useInfiniteScroll'
import { useListDetail } from '@/composables/useListDetail'
import { useRoomBelow } from '@/composables/useRoomBelow'
import { useSaveQueue } from '@/composables/useSaveQueue'
import type { ChipOption } from '@/utils/chips'
import ChipGroup from '@/components/ChipGroup.vue'
import ConfirmButton from '@/components/ConfirmButton.vue'
import DetailModal from '@/components/DetailModal.vue'
import TownDetail from './TownDetail.vue'
import TownStamp from './TownStamp.vue'

// The passport: a stamp for every town, the visits before the towns only driven through, and the
// driver's own collections of them. On a desktop the picked town stands beside the stamps, on a
// narrower screen it opens in a dialog, as in the trip log.
const props = defineProps<{
  vin: string
  world: WorldView
  /** Reads the page again after a change; done once it shows. */
  reload: () => Promise<unknown>
}>()

const { t } = useI18n()
const id = useId()
const connection = useConnection()
const errorMessage = useErrorMessage()

// 'all', 'visit', 'passage' or a collection's id.
type Filter = string
const filter = ref<Filter>('all')
const collection = computed(
  () => props.world.collections.find((c) => String(c.id) === filter.value) ?? null,
)
const byKind = (kind: WorldTown['kind']) => props.world.towns.filter((town) => town.kind === kind)

const filterOptions = computed((): ChipOption<Filter>[] => [
  { value: 'all', label: t('world.passport.all', { n: props.world.towns.length }) },
  { value: 'visit', label: t('world.passport.visits', { n: byKind('visit').length }) },
  { value: 'passage', label: t('world.passport.passages', { n: byKind('passage').length }) },
  ...props.world.collections.map((c) => ({
    value: String(c.id),
    label: c.name,
    icon: 'folder-open',
  })),
])

const towns = computed(() => {
  if (collection.value) {
    const inside = new Set(collection.value.townIds)
    return props.world.towns.filter((town) => inside.has(town.id))
  }
  if (filter.value === 'visit' || filter.value === 'passage') return byKind(filter.value)
  return [...byKind('visit'), ...byKind('passage')]
})
// A collection that was removed leaves the filter naming nothing.
watch(collection, (now, before) => {
  if (before && !now && !['all', 'visit', 'passage'].includes(filter.value)) filter.value = 'all'
})

const { displayItems, sentinelRef, reset } = useInfiniteScroll(towns, 24)
watch(filter, reset)

const { wide, selected, inDialog, pick, clear } = useListDetail<WorldTown, number>(
  (key) => props.world.towns.find((town) => town.id === key),
  () => towns.value[0],
)
const panel = useTemplateRef<HTMLElement>('panel')
useRoomBelow(panel)

// ── Making a collection ───────────────────────────────────────

const naming = ref(false)
const name = ref('')
const { save, failure, saving } = useSaveQueue(() => props.reload())

async function addCollection() {
  if (!name.value.trim()) return
  let made: number | null = null
  const saved = await save(async () => {
    // Empty for a start: a town goes in from its own detail.
    made = (await worldApi.addCollection(props.vin, name.value.trim(), [])).id
  })
  if (!saved) return
  naming.value = false
  name.value = ''
  if (made !== null) filter.value = String(made)
}

const stampName = (town: WorldTown) =>
  town.kind === 'passage'
    ? t('world.passport.passedStamp', { town: town.name })
    : t('world.passport.visitedStamp', { town: town.name }, town.visits)
</script>

<template>
  <section class="world-passport" :aria-label="t('world.tabs.passport')">
    <div class="world-passport__bar">
      <ChipGroup
        v-model="filter"
        :options="filterOptions"
        :group-label="t('world.passport.filter')"
      />
      <button
        v-if="connection.reachable && !naming"
        type="button"
        class="btn btn-outline-secondary btn-sm"
        @click="naming = true"
      >
        <font-awesome-icon icon="plus" />{{ t('world.collections.new') }}
      </button>
      <ConfirmButton
        v-if="collection && connection.reachable"
        class="btn-outline-secondary btn-sm"
        icon="trash"
        :disabled="saving"
        :label="t('world.collections.remove')"
        :confirm-label="t('world.collections.removeConfirm')"
        @confirm="save(() => worldApi.removeCollection(vin, collection!.id))"
      />
    </div>

    <form v-if="naming" class="world-passport__form" @submit.prevent="addCollection">
      <label :for="`${id}-name`" class="text-sm">{{ t('world.collections.name') }}</label>
      <input
        :id="`${id}-name`"
        v-model="name"
        type="text"
        class="form-control"
        :maxlength="WORLD_COLLECTION_NAME_MAX_LENGTH"
        :placeholder="t('world.collections.namePlaceholder')"
        :disabled="saving"
      />
      <button type="submit" class="btn btn-primary" :disabled="saving || !name.trim()">
        {{ t('world.collections.save') }}
      </button>
      <button type="button" class="btn btn-outline-secondary" @click="naming = false">
        {{ t('common.cancel') }}
      </button>
    </form>
    <p v-if="failure" class="text-sm text-danger" role="alert">{{ errorMessage(failure) }}</p>

    <p v-if="world.towns.length === 0" class="empty-state">{{ t('world.passport.empty') }}</p>
    <p v-else-if="towns.length === 0" class="empty-state">
      {{ collection ? t('world.collections.empty') : t('world.passport.none') }}
    </p>
    <div v-else class="list-detail">
      <div class="world-card world-passport__page">
        <ul class="world-passport__stamps">
          <li v-for="town in displayItems" :key="town.id">
            <button
              type="button"
              class="world-stamp-button"
              :class="{ 'world-stamp-button--picked': wide && selected?.id === town.id }"
              :aria-pressed="wide ? selected?.id === town.id : undefined"
              :aria-label="stampName(town)"
              @click="pick(town.id)"
            >
              <TownStamp :town="town" />
              <span class="world-stamp-button__name">{{ town.name }}</span>
            </button>
          </li>
        </ul>
        <div ref="sentinelRef" aria-hidden="true" />
      </div>

      <aside
        v-if="wide && selected"
        ref="panel"
        class="list-detail__panel"
        :aria-label="selected.name"
      >
        <TownDetail
          :key="selected.id"
          :vin="vin"
          :town="selected"
          :areas="world.areas"
          :grid-latitude="world.gridLatitude"
          :collections="world.collections"
          :reload="reload"
        />
      </aside>
    </div>

    <DetailModal :open="inDialog" :title="t('world.town.title')" @close="clear">
      <TownDetail
        v-if="inDialog && selected"
        :key="selected.id"
        :vin="vin"
        :town="selected"
        :areas="world.areas"
        :grid-latitude="world.gridLatitude"
        :collections="world.collections"
        :reload="reload"
      />
    </DetailModal>
  </section>
</template>
