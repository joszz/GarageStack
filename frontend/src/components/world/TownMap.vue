<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import type { WorldArea, WorldTown } from '@/services/worldApi'
import { cellCentre, cellCorners, hexSide } from '@/utils/hexGrid'
import { fitTo, inkOf, insideOutline } from '@/utils/worldArt'

// How much of a town the car has seen: the town's outline with the hexagons it has been in. A
// drawing rather than a map, so a list of towns needs no tiles.
const props = defineProps<{
  town: WorldTown
  areas: readonly WorldArea[]
  gridLatitude: number
}>()

const { t } = useI18n()

const paths = computed(() => {
  const outline = props.town.outline
  if (!outline) return null
  const side = hexSide(props.gridLatitude)
  const cells = props.areas
    .filter((area) => insideOutline(cellCentre(area, side), outline))
    .map((area) => cellCorners(area, side))
  const path = fitTo(outline, { x: 6, y: 6, width: 308, height: 188 })
  return { outline: path(outline, true), cells: path(cells, true) }
})
</script>

<template>
  <svg
    v-if="paths"
    class="town-map"
    :class="inkOf(town.regionIndex)"
    viewBox="0 0 320 200"
    role="img"
    :aria-label="t('world.town.mapLabel', { town: town.name })"
  >
    <path class="town-map__ground" :d="paths.outline" />
    <path class="town-map__cells" :d="paths.cells" />
    <path class="town-map__outline" :d="paths.outline" />
  </svg>
</template>
