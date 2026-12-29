<script setup lang="ts">
import '@/assets/world.css'
import { computed, onUnmounted, shallowRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useVehicleStore } from '@/stores/vehicle'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { worldApi, type WorldTripNews } from '@/services/worldApi'
import { useWorldText } from '@/composables/useWorldText'
import { formatNumber } from '@/utils/format'
import TownStamp from './TownStamp.vue'
import WorldBadge from './WorldBadge.vue'

// What a trip added to My world, in the trip's details: a new town's stamp, a badge, new ground.
// Nothing at all for a trip along the usual roads, nor when it cannot be loaded: it is an extra.
const props = defineProps<{ tripId: number }>()

/** The most stamps and badges shown: a holiday's first day can bring a dozen. */
const MAX_PIECES = 6
/** Rounds of looking up this trip's own towns; the page asks for whatever is left. */
const MAX_ROUNDS = 3

const { t } = useI18n()
const vehicleStore = useVehicleStore()
const settings = useUiSettingsStore()
const { inMyUnits, badgeName } = useWorldText()

const news = shallowRef<WorldTripNews | null>(null)
let run = 0

watch(
  () => [vehicleStore.activeVin, props.tripId] as const,
  async ([vin, tripId]) => {
    const current = ++run
    news.value = null
    if (!vin) return
    try {
      const first = await worldApi.tripNews(vin, tripId)
      if (current !== run) return
      news.value = first
      for (let round = 0; round < MAX_ROUNDS; round += 1) {
        if (current !== run || !news.value?.placesPending || !settings.placeNamesEnabled) return
        const { found } = await worldApi.lookUp(vin, tripId)
        if (current !== run || found === 0) return
        const updated = await worldApi.tripNews(vin, tripId)
        if (current !== run) return
        news.value = updated
      }
    } catch {
      // Hidden trips, a server that is away: the details simply have no such part.
      if (current === run) news.value = null
    }
  },
  { immediate: true },
)
onUnmounted(() => {
  run += 1
})

const feats = computed(() => (news.value?.feats ?? []).filter(inMyUnits))
// The visits first: a town driven through is worth less room.
const towns = computed(() =>
  [...(news.value?.newTowns ?? [])].sort(
    (a, b) => Number(b.kind === 'visit') - Number(a.kind === 'visit'),
  ),
)
const visited = computed(() => towns.value.filter((town) => town.kind === 'visit'))
const shownTowns = computed(() =>
  // Passages only when there is nothing better to show.
  (visited.value.length > 0 ? visited.value : towns.value.slice(0, 2)).slice(
    0,
    Math.max(1, MAX_PIECES - feats.value.length),
  ),
)

const sentence = computed(() => {
  if (!news.value) return ''
  const parts = [
    ...(visited.value[0] ? [t('world.news.firstTime', { town: visited.value[0].name })] : []),
    ...(news.value.newAreas > 0
      ? [
          t('world.news.areas', news.value.newAreas, {
            named: { n: formatNumber(news.value.newAreas, 0, true) },
          }),
        ]
      : []),
    ...feats.value.map((feat) => t('world.news.badge', { name: badgeName(feat) })),
  ]
  return parts.join(' ')
})
const hasNews = computed(() => sentence.value !== '')
</script>

<template>
  <section v-if="hasNews" class="trip-news">
    <h3 class="card-title">
      <font-awesome-icon icon="map-location-dot" />
      {{ t('world.news.title') }}
    </h3>
    <div v-if="shownTowns.length + feats.length > 0" class="trip-news__pieces" aria-hidden="true">
      <TownStamp v-for="town in shownTowns" :key="town.id" class="trip-news__piece" :town="town" />
      <WorldBadge
        v-for="feat in feats.slice(0, MAX_PIECES)"
        :key="`${feat.kind}-${feat.value}`"
        class="trip-news__piece"
        :feat="feat"
      />
    </div>
    <p class="text-sm">{{ sentence }}</p>
    <RouterLink class="trip-news__link text-sm" :to="{ name: 'myWorld' }">
      {{ t('world.open') }}<font-awesome-icon icon="arrow-right" aria-hidden="true" />
    </RouterLink>
  </section>
</template>
