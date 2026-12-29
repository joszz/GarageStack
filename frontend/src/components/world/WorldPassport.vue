<script setup lang="ts">
import { computed, nextTick, ref, useTemplateRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { worldApi, type WorldTown, type WorldView } from '@/services/worldApi'
import { useConnection } from '@/composables/useConnection'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { useInfiniteScroll } from '@/composables/useInfiniteScroll'
import { useListDetail } from '@/composables/useListDetail'
import { usePile } from '@/composables/usePile'
import { useRoomBelow } from '@/composables/useRoomBelow'
import { useSaveQueue } from '@/composables/useSaveQueue'
import type { ChipOption } from '@/utils/chips'
import ChipGroup from '@/components/ChipGroup.vue'
import ConfirmButton from '@/components/ConfirmButton.vue'
import DetailModal from '@/components/DetailModal.vue'
import TownDetail from './TownDetail.vue'
import TownStamp from './TownStamp.vue'
import WorldPile from './WorldPile.vue'

// The passport: a stamp for every town, the visits before the towns only driven through, and the
// driver's own collections of them. A few show, the others lie in a pile. On a desktop the picked town stands beside the stamps, on a
// narrower screen it opens in a dialog, as in the trip log.
const props = defineProps<{
  vin: string
  world: WorldView
  /** Reads the page again after a change; done once it shows. */
  reload: () => Promise<unknown>
}>()

const { t } = useI18n()
const connection = useConnection()
const errorMessage = useErrorMessage()

// 'all', 'visit', 'passage' or a collection's id.
type Filter = string
const filter = ref<Filter>('all')
const collection = computed(
  () => props.world.collections.find((c) => String(c.id) === filter.value) ?? null,
)
const byKind = (kind: WorldTown['kind']) => props.world.towns.filter((town) => town.kind === kind)

const kindOptions = computed((): ChipOption<Filter>[] => [
  { value: 'all', label: t('world.passport.all', { n: props.world.towns.length }) },
  { value: 'visit', label: t('world.passport.visits', { n: byKind('visit').length }) },
  { value: 'passage', label: t('world.passport.passages', { n: byKind('passage').length }) },
])
const collectionOptions = computed((): ChipOption<Filter>[] =>
  props.world.collections.map((c) => ({
    value: String(c.id),
    label: c.name,
    icon: 'folder-open',
  })),
)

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

const { open: allShown, canPile, shown, piled } = usePile(towns)
const { displayItems, sentinelRef, reset } = useInfiniteScroll(shown, 24)
watch([filter, allShown], reset)

const { wide, selected, inDialog, pick, clear } = useListDetail<WorldTown, number>(
  (key) => props.world.towns.find((town) => town.id === key),
  () => towns.value[0],
)
const panel = useTemplateRef<HTMLElement>('panel')
useRoomBelow(panel)

const { save, failure, saving } = useSaveQueue(() => props.reload())

const page = useTemplateRef<HTMLElement>('page')
async function removeCollection(id: number) {
  if (!(await save(() => worldApi.removeCollection(props.vin, id)))) return
  // The button that had the focus went with the collection.
  await nextTick()
  page.value?.focus({ preventScroll: true })
}

const stampName = (town: WorldTown) =>
  town.kind === 'passage'
    ? t('world.passport.passedStamp', { town: town.name })
    : t('world.passport.visitedStamp', { town: town.name }, town.visits)
</script>

<template>
  <section ref="page" class="world-passport" tabindex="-1" :aria-label="t('world.tabs.passport')">
    <p v-if="failure" class="text-sm text-danger" role="alert">{{ errorMessage(failure) }}</p>

    <p v-if="world.towns.length === 0" class="empty-state">{{ t('world.passport.empty') }}</p>
    <div v-else class="list-detail">
      <div class="world-card world-passport__page">
        <ChipGroup
          v-model="filter"
          class="toggle-chip-group--segmented world-choice"
          :options="kindOptions"
          :group-label="t('world.passport.filter')"
        />
        <!-- Made from a town (TownDetail), so there is nothing here for whoever has none. -->
        <div v-if="collectionOptions.length > 0" class="world-passport__collections">
          <ChipGroup
            v-model="filter"
            :options="collectionOptions"
            :group-label="t('world.collections.title')"
          />
          <ConfirmButton
            v-if="collection && connection.reachable"
            class="btn-outline-secondary btn-sm"
            icon="trash"
            :disabled="saving"
            :label="t('world.collections.remove')"
            :confirm-label="t('world.collections.removeConfirm')"
            @confirm="removeCollection(collection.id)"
          />
        </div>
        <p v-if="towns.length === 0" class="empty-state">
          {{ collection ? t('world.collections.empty') : t('world.passport.none') }}
        </p>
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
        <WorldPile
          v-if="canPile"
          v-slot="{ item }"
          v-model:open="allShown"
          :items="piled"
          :label="t('world.moreTowns', piled.length)"
        >
          <TownStamp :town="item" />
        </WorldPile>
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
