<script setup lang="ts">
import { computed, onUnmounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { LMap } from '@vue-leaflet/vue-leaflet'
import type { WorldView } from '@/services/worldApi'
import { useBasemap } from '@/composables/useBasemap'
import { useLeafletMap } from '@/composables/useLeafletMap'
import { useWorldText } from '@/composables/useWorldText'
import { useUiSettingsStore } from '@/stores/settingsUi'
import type { ChipOption } from '@/utils/chips'
import { localDateKey, localDay, MS_PER_DAY } from '@/utils/dates'
import { formatNumber } from '@/utils/format'
import { basemapVariant } from '@/utils/basemapStyle'
import { DEFAULT_MAP_CENTER, L, type LeafletMap } from '@/utils/leaflet'
import {
  cellCorners,
  cellFactor,
  hexSide,
  outlineOf,
  parentCell,
  type HexCell,
} from '@/utils/hexGrid'
import ChipGroup from '@/components/ChipGroup.vue'

// Where the car has been, as a map it uncovers: dark until it was there, and lit for good after. The
// ground goes by hexagons of about 1 km². The Map page's heatmap answers another question, how often
// a road was driven in a period, so nothing here glows or gets hotter: ground is uncovered or it is
// not, and where the car comes day after day gets a line round it instead.
const props = defineProps<{ world: WorldView }>()

const { t } = useI18n()
const settings = useUiSettingsStore()
const { day } = useWorldText()

/** On how many days a car has to have been in an area for it to be its own ground. */
const TERRITORY_DAYS = 10
/** Playing takes this many steps whatever the length of the history, a new one each PLAY_MS. */
const PLAY_STEPS = 24
const PLAY_MS = 260
/** A cell and the six round it. */
const NEIGHBOURS = [
  [0, 0],
  [1, 0],
  [0, 1],
  [-1, 1],
  [-1, 0],
  [0, -1],
  [1, -1],
] as const

const wrapper = ref<HTMLElement | null>(null)
const { mapInstance, bindMapReady } = useLeafletMap(wrapper)
useBasemap(mapInstance)

type Show = 'all' | 'month'
const show = ref<Show>('all')
const showOptions = computed((): ChipOption<Show>[] => [
  { value: 'all', label: t('world.map.all') },
  { value: 'month', label: t('world.map.month') },
])

// ── The days the slider runs over ─────────────────────────────

const firstDay = computed(() =>
  props.world.areas.reduce((first, a) => (a.firstOn < first ? a.firstOn : first), today()),
)
const lastStep = computed(() =>
  Math.round((localDay(today()).getTime() - localDay(firstDay.value).getTime()) / MS_PER_DAY),
)
// Null follows today, so the map does not stay behind when a trip comes in.
const pickedStep = ref<number | null>(null)
const step = computed(() => Math.min(pickedStep.value ?? lastStep.value, lastStep.value))
const until = computed(() => {
  const date = localDay(firstDay.value)
  date.setDate(date.getDate() + step.value)
  return localDateKey(date)
})
const monthStart = `${today().slice(0, 8)}01`

function today(): string {
  return localDateKey(new Date())
}

let player: ReturnType<typeof setInterval> | undefined
const playing = ref(false)

function stop() {
  clearInterval(player)
  playing.value = false
}

function play() {
  if (playing.value) return stop()
  show.value = 'all'
  pickedStep.value = 0
  playing.value = true
  const stride = Math.max(1, Math.ceil(lastStep.value / PLAY_STEPS))
  player = setInterval(() => {
    if (step.value >= lastStep.value) {
      pickedStep.value = null
      stop()
    } else pickedStep.value = step.value + stride
  }, PLAY_MS)
}

function slideTo(event: Event) {
  stop()
  show.value = 'all'
  const value = Number((event.target as HTMLInputElement).value)
  pickedStep.value = value >= lastStep.value ? null : value
}

const shownAreas = computed(() => props.world.areas.filter((a) => a.firstOn <= until.value))
const newAreas = computed(() => props.world.areas.filter((a) => a.firstOn >= monthStart))
const territory = computed(() => props.world.areas.filter((a) => a.days >= TERRITORY_DAYS))
// Only on the world as it is today: nobody remembers which ground was theirs by which day.
const showsTerritory = computed(
  () => show.value === 'all' && pickedStep.value === null && territory.value.length > 0,
)
// This month is told of the world as it is today, not of a day the slider was left at.
watch(show, (now) => {
  if (now !== 'month') return
  stop()
  pickedStep.value = null
})
const count = computed(() =>
  show.value === 'month' ? newAreas.value.length : shownAreas.value.length,
)
const countLabel = computed(() =>
  t(show.value === 'month' ? 'world.map.newAreas' : 'world.map.areas', count.value, {
    named: { n: formatNumber(count.value, 0, true) },
  }),
)

// ── Drawing ───────────────────────────────────────────────────

let layers: L.LayerGroup | null = null
// One renderer for every drawing: Leaflet keeps each on the map as a layer of its own. As SVG, and
// well past the edges of the map: what a drag brings into view before it ends is dark already.
let renderer: L.SVG | null = null

// Leaflet cannot read CSS variables, so the theme's colours are looked up when drawing.
function token(name: string): string {
  return getComputedStyle(document.documentElement).getPropertyValue(name).trim() || '#3b82f6'
}

// The dark theme's own map is dark as it is: its veil is nearly black, and what the car uncovered
// is lifted off it with a wash of blue. The two light maps take a slate one.
const onDarkMap = computed(
  () => basemapVariant(settings.effectiveTheme, settings.colorfulMaps) === 'dark',
)
// Dragging the slider asks for many drawings between two frames: one is enough.
let nextFrame = 0
function drawSoon() {
  cancelAnimationFrame(nextFrame)
  nextFrame = requestAnimationFrame(draw)
}

const WORLD: [number, number][] = [
  [-85, -540],
  [-85, 540],
  [85, 540],
  [85, -540],
]

function draw() {
  const map = mapInstance.value
  if (!map) return
  layers?.remove()
  const svg = (renderer ??= L.svg({ padding: 1 }))
  const group = (layers = L.layerGroup().addTo(map))
  const still = { renderer: svg, interactive: false }

  const side = hexSide(props.world.gridLatitude)
  const factor = cellFactor(map.getZoom(), side)
  // Zoomed out, the cells under one bigger cell are drawn as that one.
  const drawn = (cells: readonly HexCell[]) => {
    const parents = new Map<string, HexCell>()
    for (const cell of cells) {
      const parent = parentCell(cell, side, factor)
      parents.set(`${parent.q},${parent.r}`, parent)
    }
    return [...parents.values()]
  }
  const corners = (cells: readonly HexCell[]) =>
    cells.map((cell) => cellCorners(cell, side * factor))
  const wash = (cells: readonly HexCell[], fillColor: string, fillOpacity: number) =>
    L.polygon(
      corners(cells).map((ring) => [ring]),
      { ...still, stroke: false, fillColor, fillOpacity },
    ).addTo(group)
  const lineRound = (cells: readonly HexCell[], color: string, weight: number) =>
    L.polyline(outlineOf(cells, side * factor), { ...still, color, weight }).addTo(group)

  const uncovered = drawn(shownAreas.value)
  // The whole world with the uncovered ground cut out of it.
  L.polygon([WORLD, ...corners(uncovered)], {
    ...still,
    stroke: false,
    fillRule: 'evenodd',
    fillColor: onDarkMap.value ? token('--color-bg') : '#1e293b',
    fillOpacity: onDarkMap.value ? 0.8 : 0.72,
  }).addTo(group)
  if (uncovered.length === 0) return

  const blue = token('--color-primary')
  wash(uncovered, blue, onDarkMap.value ? 0.3 : 0.1)
  lineRound(uncovered, blue, 2.5)

  if (show.value === 'month') {
    const fresh = drawn(newAreas.value)
    const amber = token('--color-warning')
    wash(fresh, amber, 0.55)
    lineRound(fresh, amber, 2.5)
  } else if (showsTerritory.value) {
    // Its neighbours come along, so the line runs round the ground and not through it.
    const around = territory.value.flatMap(({ q, r }) =>
      NEIGHBOURS.map(([dq, dr]) => ({ q: q + dq, r: r + dr })),
    )
    lineRound(drawn(around), token('--series-5'), 3)
  }
}

// Framed again as a long history comes in, a part at a time, until someone moves the map themselves.
let moved = false
let framed = 0

function frame(map: LeafletMap) {
  if (moved || props.world.areas.length === framed || props.world.areas.length === 0) return
  framed = props.world.areas.length
  const side = hexSide(props.world.gridLatitude)
  const bounds = L.latLngBounds(props.world.areas.map((a) => cellCorners(a, side)[0]!))
  map.fitBounds(bounds.pad(0.04), { animate: false, maxZoom: 13 })
}

// Half steps, so the areas fill the map instead of waiting for the next whole zoom level.
const mapOptions = {
  zoomSnap: 0.5,
  zoomControl: true,
  attributionControl: true,
  worldCopyJump: true,
}

function onMapReady(map: LeafletMap) {
  bindMapReady(map, (ready) => {
    frame(ready)
    draw()
    ready.on('zoomend', draw)
    // By hand, in any of the ways there are; framing the areas does none of these.
    for (const gesture of ['mousedown', 'touchstart', 'wheel', 'keydown'])
      ready.getContainer().addEventListener(gesture, () => (moved = true), { passive: true })
  })
}

watch(
  () => props.world,
  () => {
    if (mapInstance.value) frame(mapInstance.value)
  },
  { flush: 'post' },
)
watch(
  [() => props.world, show, step, showsTerritory, () => settings.effectiveTheme, onDarkMap],
  drawSoon,
  { flush: 'post' },
)
onUnmounted(() => {
  stop()
  cancelAnimationFrame(nextFrame)
})
</script>

<template>
  <section class="world-card" :aria-label="t('world.tabs.map')">
    <div class="world-map__bar">
      <ChipGroup
        v-model="show"
        class="toggle-chip-group--segmented world-choice"
        :options="showOptions"
        :group-label="t('world.map.show')"
      />
      <p class="world-map__count" aria-live="polite">{{ countLabel }}</p>
    </div>
    <div ref="wrapper" class="world-map" role="group" :aria-label="t('world.map.label')">
      <LMap
        :zoom="10"
        :center="DEFAULT_MAP_CENTER"
        :options="mapOptions"
        class="world-map__canvas"
        @ready="onMapReady"
      />
    </div>
    <div v-if="lastStep > 0" class="world-timeline">
      <button
        type="button"
        class="btn btn-primary world-timeline__play"
        :aria-label="playing ? t('world.map.stop') : t('world.map.play')"
        :title="playing ? t('world.map.stop') : t('world.map.play')"
        @click="play"
      >
        <font-awesome-icon :icon="playing ? 'pause' : 'play'" />
      </button>
      <label class="world-timeline__label range-control">
        <span>{{ t('world.map.until', { date: day(until) }) }}</span>
        <input
          type="range"
          min="0"
          :max="lastStep"
          :value="step"
          :aria-valuetext="day(until)"
          @input="slideTo"
        />
      </label>
    </div>
    <ul class="world-key">
      <li>
        <span class="world-key__area" aria-hidden="true" />{{
          show === 'month' ? t('world.map.keyBefore') : t('world.map.keyArea')
        }}
      </li>
      <li v-if="show === 'month'">
        <span class="world-key__area world-key__area--new" aria-hidden="true" />{{
          t('world.map.month')
        }}
      </li>
      <li>
        <span class="world-key__area world-key__area--hidden" aria-hidden="true" />{{
          t('world.map.keyHidden')
        }}
      </li>
      <li v-if="showsTerritory">
        <span class="world-key__area world-key__area--own" aria-hidden="true" />{{
          t('world.map.keyTerritory', { n: TERRITORY_DAYS })
        }}
      </li>
    </ul>
  </section>
</template>
