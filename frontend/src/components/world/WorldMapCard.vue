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

// Where the car has been, as hexagons over a quiet map: every one it was ever in, since the first
// trip. The Map page's heatmap answers another question, how often a road was driven in a period,
// so nothing here glows or gets hotter: an area is discovered or it is not, and where the car comes
// day after day gets a line round it instead.
const props = defineProps<{ world: WorldView }>()

const { t } = useI18n()
const settings = useUiSettingsStore()
const { day } = useWorldText()

/** On how many days a car has to have been in an area for it to be its own ground. */
const TERRITORY_DAYS = 10
/** Playing takes this many steps whatever the length of the history, a new one each PLAY_MS. */
const PLAY_STEPS = 24
const PLAY_MS = 260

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
// One canvas for every drawing: Leaflet keeps each renderer on the map as a layer of its own.
let canvas: L.Canvas | null = null

// A canvas cannot read CSS variables, so the theme's colours are looked up when drawing.
function token(name: string): string {
  return getComputedStyle(document.documentElement).getPropertyValue(name).trim() || '#3b82f6'
}

// How many times wider than an area of about 1 km² the hexagons are drawn, by how far out the map is.
const drawnFactor = ref(1)
const areaKey = computed(() =>
  t('world.map.keyArea', { n: formatNumber(drawnFactor.value ** 2, 0, true) }),
)

// The full-colour map is a light one in either theme, so it takes a white veil and dark lines: a dark
// veil turns it to grey mud, with the areas lost in it.
const onColourMap = computed(
  () => basemapVariant(settings.effectiveTheme, settings.colorfulMaps) === 'colorful',
)

function draw() {
  const map = mapInstance.value
  if (!map) return
  const paper = onColourMap.value ? '#fff' : token('--color-bg')
  const ink = onColourMap.value ? '#0f172a' : token('--color-text')
  layers?.remove()
  const renderer = (canvas ??= L.canvas({ padding: 0.3 }))
  layers = L.layerGroup().addTo(map)

  // The streets step back behind a veil of the page's own colour, so this never reads as the Map page.
  L.rectangle(
    [
      [-85, -540],
      [85, 540],
    ],
    {
      renderer,
      stroke: false,
      fillColor: paper,
      fillOpacity: 0.45,
      interactive: false,
    },
  ).addTo(layers)

  const side = hexSide(props.world.gridLatitude)
  const factor = cellFactor(map.getZoom(), side)
  drawnFactor.value = factor
  const drawCells = (cells: readonly HexCell[], color: string, opacity: number) => {
    // Zoomed out, the cells under one bigger cell are drawn as that one.
    const shown = new Map<string, HexCell>()
    for (const cell of cells) {
      const parent = parentCell(cell, side, factor)
      shown.set(`${parent.q},${parent.r}`, parent)
    }
    if (shown.size === 0) return
    L.polygon(
      [...shown.values()].map((cell) => [cellCorners(cell, side * factor)]),
      {
        renderer,
        color: paper,
        weight: 1,
        opacity: 0.55,
        fillColor: color,
        fillOpacity: opacity,
        interactive: false,
      },
    ).addTo(layers!)
  }

  const isNew = new Set(newAreas.value)
  if (show.value === 'month') {
    drawCells(
      props.world.areas.filter((a) => !isNew.has(a)),
      token('--color-primary'),
      0.2,
    )
    drawCells(newAreas.value, token('--color-warning'), 0.85)
    return
  }
  drawCells(shownAreas.value, token('--color-primary'), 0.72)
  if (showsTerritory.value) {
    // Its neighbours come along, so the line runs round the ground and not through it.
    const around = new Map<string, HexCell>()
    for (const { q, r } of territory.value) {
      for (const [dq, dr] of [
        [0, 0],
        [1, 0],
        [0, 1],
        [-1, 1],
        [-1, 0],
        [0, -1],
        [1, -1],
      ] as const) {
        const cell = parentCell({ q: q + dq, r: r + dr }, side, factor)
        around.set(`${cell.q},${cell.r}`, cell)
      }
    }
    L.polyline(outlineOf([...around.values()], side * factor), {
      renderer,
      color: ink,
      weight: 2.5,
      interactive: false,
    }).addTo(layers)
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
  [() => props.world, show, step, showsTerritory, () => settings.effectiveTheme, onColourMap],
  draw,
  { flush: 'post' },
)
onUnmounted(stop)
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
      <li><span class="world-key__area" aria-hidden="true" />{{ areaKey }}</li>
      <li v-if="showsTerritory">
        <span class="world-key__area world-key__area--own" aria-hidden="true" />{{
          t('world.map.keyTerritory', { n: TERRITORY_DAYS })
        }}
      </li>
    </ul>
  </section>
</template>
