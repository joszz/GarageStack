<script setup lang="ts">
import '@/assets/listDetail.css'
import '@/assets/world.css'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRoute, useRouter } from 'vue-router'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { useWorld } from '@/composables/useWorld'
import type { ChipOption } from '@/utils/chips'
import ChipGroup from '@/components/ChipGroup.vue'
import SkeletonCard from '@/components/SkeletonCard.vue'
import ViewHeader from '@/components/ViewHeader.vue'
import WorldAlbumPage from '@/components/world/WorldAlbumPage.vue'
import WorldBadgesCard from '@/components/world/WorldBadgesCard.vue'
import WorldMapCard from '@/components/world/WorldMapCard.vue'
import WorldPassport from '@/components/world/WorldPassport.vue'

// My world: where this car has ever been, as a map that fills in, a passport with a stamp for each
// town and an album of the trips worth remembering. An extra to come across, not a page the app is about: it
// is reached from Statistics and from a trip that has something new, never notifies, and shows only
// what happened, with nothing left to complete.

const { t } = useI18n()
const route = useRoute()
const router = useRouter()
const errorMessage = useErrorMessage()
const { vin, world, album, loading, error, lookingUp, load, reload } = useWorld()

// The part of the page is in its address, so Back returns to it after a trip was opened.
const TABS = ['map', 'passport', 'album'] as const
type Tab = (typeof TABS)[number]
const tab = computed<Tab>({
  get: () => TABS.find((name) => route.hash === `#${name}`) ?? 'map',
  set: (name) => void router.replace({ hash: name === 'map' ? '' : `#${name}` }),
})
const tabOptions = computed((): ChipOption<Tab>[] => [
  { value: 'map', label: t('world.tabs.map'), icon: 'map' },
  { value: 'passport', label: t('world.tabs.passport'), icon: 'passport' },
  { value: 'album', label: t('world.tabs.album'), icon: 'images' },
])
const isEmpty = computed(() => world.value !== null && world.value.areas.length === 0)
const reading = computed(() => (world.value?.tripsPending ?? 0) > 0)
</script>

<template>
  <div class="view-container my-world">
    <ViewHeader :title="t('world.title')" :subtitle="t('world.subtitle')" />

    <ChipGroup
      v-model="tab"
      class="toggle-chip-group--segmented world-choice my-world__tabs"
      :options="tabOptions"
      :group-label="t('world.title')"
    />

    <p v-if="reading" class="page-notice" role="status">
      <font-awesome-icon icon="route" aria-hidden="true" />
      {{ t('world.reading', world!.tripsPending) }}
    </p>
    <p v-else-if="lookingUp && world?.placesPending" class="page-notice" role="status">
      <font-awesome-icon icon="location-dot" aria-hidden="true" />
      {{ t('world.lookingUp') }}
    </p>

    <div v-if="error" class="empty-state text-danger" role="alert">
      <p>{{ errorMessage(error) }}</p>
      <button type="button" class="btn btn-outline-secondary btn-sm" @click="load">
        {{ t('common.retry') }}
      </button>
    </div>
    <div v-else-if="loading && !world" class="status-grid">
      <SkeletonCard icon="map" />
      <SkeletonCard icon="passport" />
      <SkeletonCard icon="images" />
    </div>
    <p v-else-if="isEmpty && !reading" class="empty-state">
      <font-awesome-icon icon="route" aria-hidden="true" />
      {{ t('world.empty') }}
    </p>
    <template v-else-if="vin && world && album">
      <template v-if="tab === 'map'">
        <WorldMapCard :world="world" />
        <WorldBadgesCard :feats="world.feats" />
      </template>
      <WorldPassport v-else-if="tab === 'passport'" :vin="vin" :world="world" :reload="reload" />
      <WorldAlbumPage v-else :vin="vin" :album="album" :reload="reload" />
    </template>
  </div>
</template>
