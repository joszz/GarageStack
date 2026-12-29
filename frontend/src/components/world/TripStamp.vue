<script setup lang="ts">
import { computed, useId } from 'vue'
import type { WorldStamp } from '@/services/worldApi'
import { useUnits } from '@/composables/useUnits'
import { useWorldText } from '@/composables/useWorldText'
import { fitLetters, shapePath, STAMP_SCENES } from '@/utils/worldArt'

// A starred trip as a postage stamp: the paper with its perforated edge, a scene (or the driver's
// photo) with the trip's own route over it, what the driver called it, how far it went, and a
// postmark with the day. Paper is light in both themes, as a real stamp's is.
const props = defineProps<{
  stamp: WorldStamp
  /** Where the photo on it is served, when it has one. */
  photoUrl: string | null
  /** What it is called: its title, or where the trip went. */
  title: string
}>()

const id = useId()
const units = useUnits()
const { stampDay } = useWorldText()

// The perforations: 12 holes across and 15 down, a circle bitten out of the edge each.
const PAPER = (() => {
  const [width, height, radius] = [200, 250, 5]
  let path = 'M0 0'
  const side = (dx: number, dy: number, holes: number, length: number) => {
    const gap = (length / holes - 2 * radius) / 2
    const hole =
      `l${dx * gap} ${dy * gap}` +
      `a${radius} ${radius} 0 0 0 ${dx * 2 * radius} ${dy * 2 * radius}` +
      `l${dx * gap} ${dy * gap}`
    path += hole.repeat(holes)
  }
  side(1, 0, 12, width)
  side(0, 1, 15, height)
  side(-1, 0, 12, width)
  side(0, -1, 15, height)
  return `${path}Z`
})()

const points = computed(() =>
  Array.from(
    { length: Math.floor(props.stamp.route.length / 2) },
    (_, i) => [props.stamp.route[2 * i]!, props.stamp.route[2 * i + 1]!] as const,
  ),
)
// Clear of the postmark in the top right corner.
const route = computed(() => shapePath([points.value], { x: 18, y: 54, width: 132, height: 88 }))
const ends = computed(() => {
  const at = [...route.value.matchAll(/(-?[\d.]+) (-?[\d.]+)/g)]
  const [first, last] = [at[0], at[at.length - 1]]
  return first && last
    ? { start: { cx: first[1], cy: first[2] }, end: { cx: last[1], cy: last[2] } }
    : null
})

const distance = computed(() =>
  units.value.measure('distance', props.stamp.distanceKm, { decimals: 0, grouped: true }),
)
const startedAt = computed(() => new Date(props.stamp.startedAt))
const titleSize = computed(() => fitLetters(props.title, 200, 15.5))
</script>

<template>
  <svg
    class="trip-stamp"
    :class="`trip-stamp--${stamp.photoId === null ? stamp.style : 'photo'}`"
    viewBox="-6 -6 212 264"
    aria-hidden="true"
  >
    <defs>
      <clipPath :id="`${id}-scene`"><rect width="168" height="160" rx="2" /></clipPath>
    </defs>
    <path class="trip-stamp__shadow" :d="PAPER" transform="translate(3 5)" />
    <path class="trip-stamp__paper" :d="PAPER" />
    <g transform="translate(16 16)">
      <g :clip-path="`url(#${id}-scene)`">
        <image
          :href="photoUrl ?? STAMP_SCENES[stamp.style]"
          width="168"
          height="160"
          preserveAspectRatio="xMidYMid slice"
        />
      </g>
      <rect class="trip-stamp__frame" width="168" height="160" rx="2" />
      <template v-if="ends">
        <path class="trip-stamp__route-edge" :d="route" />
        <path class="trip-stamp__route" :d="route" />
        <circle class="trip-stamp__end trip-stamp__end--start" v-bind="ends.start" r="6.5" />
        <circle class="trip-stamp__end trip-stamp__end--finish" v-bind="ends.end" r="6.5" />
      </template>
    </g>
    <text class="trip-stamp__title" x="16" y="201" :font-size="titleSize">{{ title }}</text>
    <text v-if="distance" class="trip-stamp__distance" x="16" y="230" font-size="22">
      {{ distance.value }}
      <tspan font-size="12" dx="3">{{ distance.unit }}</tspan>
    </text>
    <text class="trip-stamp__maker" x="184" y="230" text-anchor="end" font-size="9.5">
      GARAGESTACK
    </text>
    <g class="trip-stamp__postmark" transform="translate(166 32) rotate(-12) scale(.92)">
      <circle class="trip-stamp__postmark-disc" r="30" />
      <circle r="24" stroke-width="1.2" />
      <path
        d="M-88 -12Q-79 -18 -70 -12T-52 -12T-32 -12M-90 -2Q-81 -8 -72 -2T-54 -2T-31 -2M-88 8Q-79 2 -70 8T-52 8T-32 8"
      />
      <g class="trip-stamp__postmark-text" text-anchor="middle">
        <text y="-7" font-size="9">{{ stamp.regionCode }}</text>
        <text y="5" font-size="11">{{ stampDay(startedAt, false) }}</text>
        <text y="16" font-size="8">{{ startedAt.getFullYear() }}</text>
      </g>
    </g>
  </svg>
</template>
