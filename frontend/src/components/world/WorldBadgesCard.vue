<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import type { WorldFeat } from '@/services/worldApi'
import { usePile } from '@/composables/usePile'
import { useWorldText } from '@/composables/useWorldText'
import type { ChipOption } from '@/utils/chips'
import type { DetailFigure } from '@/utils/detailFigures'
import { badgeGroup, type BadgeGroup } from '@/utils/worldArt'
import ChipGroup from '@/components/ChipGroup.vue'
import DetailFigureList from '@/components/DetailFigureList.vue'
import DetailModal from '@/components/DetailModal.vue'
import WorldBadge from './WorldBadge.vue'
import WorldPile from './WorldPile.vue'

// The badges the car earned, and no others: what it might earn next is for it to find out, not a
// list to work through. The last few show, the others lie in a pile under them.
const props = defineProps<{ feats: readonly WorldFeat[] }>()

const { t } = useI18n()
const { badgeName, badgeHow, day, inMyUnits } = useWorldText()

const earned = computed(() => props.feats.filter(inMyUnits))

type Show = 'all' | BadgeGroup
const show = ref<Show>('all')
const showOptions = computed((): ChipOption<Show>[] => [
  { value: 'all', label: t('world.badgesShow.all') },
  { value: 'road', label: t('world.badgesShow.road') },
  { value: 'places', label: t('world.badgesShow.places') },
])
// Nothing to choose between until there are badges of both sorts.
const canFilter = computed(() => new Set(earned.value.map(badgeGroup)).size > 1)

const newestFirst = ref(true)
const badges = computed(() => {
  // Earned before GarageStack was there has no day, and comes before any that has one.
  const oldestFirst = earned.value
    .filter((feat) => show.value === 'all' || badgeGroup(feat) === show.value)
    .sort((a, b) => (a.earnedOn ?? '').localeCompare(b.earnedOn ?? ''))
  return newestFirst.value ? oldestFirst.reverse() : oldestFirst
})
const { open: allShown, canPile, shown, piled } = usePile(badges)
watch(canFilter, (can) => {
  if (!can) show.value = 'all'
})

const picked = ref<WorldFeat | null>(null)
const figures = computed((): DetailFigure[] => {
  const feat = picked.value
  if (!feat) return []
  return [
    {
      key: 'when',
      icon: 'calendar-days',
      label: t('world.badge.when'),
      measure: { value: feat.earnedOn ? day(feat.earnedOn) : t('world.badge.before'), unit: '' },
    },
    ...(feat.town
      ? [
          {
            key: 'where',
            icon: 'location-dot',
            label: t('world.badge.where'),
            measure: { value: feat.town, unit: '' },
          },
        ]
      : []),
  ]
})
</script>

<template>
  <section class="world-card">
    <div class="world-card__heading">
      <h2 class="card-title">
        <font-awesome-icon icon="award" />
        {{ t('world.badgesTitle') }}
      </h2>
      <button
        v-if="earned.length > 1"
        type="button"
        class="btn btn-outline-secondary btn-sm"
        :title="t('world.badgesSort.change')"
        @click="newestFirst = !newestFirst"
      >
        <font-awesome-icon icon="right-left" :rotation="90" />{{
          newestFirst ? t('world.badgesSort.newest') : t('world.badgesSort.oldest')
        }}
      </button>
    </div>
    <p v-if="earned.length === 0" class="text-muted">{{ t('world.badgesEmpty') }}</p>
    <template v-else>
      <ChipGroup
        v-if="canFilter"
        v-model="show"
        class="toggle-chip-group--segmented world-choice"
        :options="showOptions"
        :group-label="t('world.badgesShow.label')"
      />
      <ul class="world-badges">
        <li v-for="feat in shown" :key="`${feat.kind}-${feat.value}`">
          <button type="button" class="world-badges__item" @click="picked = feat">
            <WorldBadge :feat="feat" />
            <span class="world-badges__name">{{ badgeName(feat) }}</span>
          </button>
        </li>
      </ul>
      <WorldPile
        v-if="canPile"
        v-slot="{ item }"
        v-model:open="allShown"
        :items="piled"
        :label="t('world.moreBadges', piled.length)"
      >
        <WorldBadge :feat="item" />
      </WorldPile>
    </template>

    <DetailModal
      :open="picked !== null"
      :title="picked ? badgeName(picked) : ''"
      @close="picked = null"
    >
      <article v-if="picked" class="badge-detail">
        <WorldBadge class="badge-detail__badge" :feat="picked" />
        <p>{{ badgeHow(picked) }}</p>
        <DetailFigureList :figures="figures" />
        <RouterLink
          v-if="picked.tripId !== null && picked.tripStartedAt"
          class="btn btn-outline-secondary"
          :to="{ name: 'map', query: { trip: picked.tripId, at: picked.tripStartedAt } }"
        >
          <font-awesome-icon icon="route" />{{ t('world.badge.trip') }}
        </RouterLink>
      </article>
    </DetailModal>
  </section>
</template>
