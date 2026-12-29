<script setup lang="ts">
import { computed, useId } from 'vue'
import type { WorldTown } from '@/services/worldApi'
import { useWorldText } from '@/composables/useWorldText'
import { fitLetters, inkOf, seedOf, shapePath, stampLetters, wornSpots } from '@/utils/worldArt'

// A town as a rubber stamp in a passport: a plain rectangle for one the car drove through, a round
// one with the town's own outline for a visit, and with a scalloped edge and a count once it came
// back. Two inks, one for the lines and one for the town itself, with a few worn spots and a tilt that
// stay the same for the same town.
const props = defineProps<{ town: WorldTown }>()

const id = useId()
const { stampDay, country } = useWorldText()

const isVisit = computed(() => props.town.kind === 'visit')
const cameBack = computed(() => props.town.visits > 1)
const ink = computed(() => inkOf(props.town.inkIndex))

const name = computed(() => stampLetters(props.town.name, props.town.countryCode))
const date = computed(() => stampDay(props.town.firstOn))
// The region under the town, or the country where there is none or it is called the same.
const below = computed(() => {
  const region = props.town.region === props.town.name ? null : props.town.region
  return region
    ? stampLetters(region, props.town.countryCode)
    : stampLetters(country(props.town.countryCode) ?? '')
})
// Letters only: some countries number their regions.
const code = computed(() =>
  /^[A-Z]+$/i.test(props.town.regionCode ?? '') ? props.town.regionCode : props.town.countryCode,
)

const seed = computed(() => seedOf(`${props.town.countryCode}${props.town.name}`))
const tilt = computed(() => (seed.value % 15) - 7)
const spots = computed(() => wornSpots(seed.value, isVisit.value ? 46 : 18))

const outline = computed(() =>
  // The largest pieces only: a town's many islets are specks at this size.
  props.town.outline
    ? shapePath(props.town.outline.slice(0, 6), { x: -33, y: -53, width: 66, height: 66 }, true)
    : null,
)

// The half circle the name is set on is about 218 units long.
const nameSize = computed(() => fitLetters(name.value.text, 205, 22))
const belowSize = computed(() => fitLetters(below.value.text, 165, 13, 6))
const passageSize = computed(() => fitLetters(name.value.text, 194, 27))

// 28 scallops round the edge of a stamp that was used again.
const SCALLOPS = (() => {
  const point = (i: number) => {
    const angle = (2 * Math.PI * i) / 28
    return `${(105 * Math.cos(angle)).toFixed(1)} ${(105 * Math.sin(angle)).toFixed(1)}`
  }
  const arcs = Array.from({ length: 28 }, (_, i) => `A11.8 11.8 0 0 1 ${point(i + 1)}`)
  return `M${point(0)}${arcs.join('')}Z`
})()
const STAR = 'M0 -8L2.3 -2.7L8 -2.2L3.7 1.6L5 7.2L0 4.2L-5 7.2L-3.7 1.6L-8 -2.2L-2.3 -2.7Z'
</script>

<template>
  <svg
    class="town-stamp"
    :class="[ink, { 'town-stamp--passage': !isVisit }]"
    :viewBox="isVisit ? '-124 -124 248 248' : '-124 -66 248 132'"
    aria-hidden="true"
  >
    <defs>
      <mask
        :id="`${id}-worn`"
        maskUnits="userSpaceOnUse"
        x="-130"
        y="-130"
        width="260"
        height="260"
      >
        <rect x="-130" y="-130" width="260" height="260" fill="#fff" />
        <ellipse v-for="(spot, i) in spots" :key="i" v-bind="spot" />
      </mask>
      <template v-if="isVisit">
        <path :id="`${id}-over`" d="M-69.5 0A69.5 69.5 0 0 1 69.5 0" />
        <path :id="`${id}-under`" d="M-82 0A82 82 0 0 0 82 0" />
      </template>
    </defs>

    <g v-if="isVisit" :transform="`rotate(${tilt})`">
      <g :mask="`url(#${id}-worn)`">
        <path v-if="cameBack" class="town-stamp__line" :d="SCALLOPS" stroke-width="3.5" />
        <g :transform="cameBack ? 'scale(.93)' : undefined">
          <circle class="town-stamp__ring" r="76" />
          <circle class="town-stamp__middle" r="62" />
          <circle class="town-stamp__line" r="98" stroke-width="5" />
          <circle class="town-stamp__line" r="90" stroke-width="1.8" />
          <circle class="town-stamp__line" r="62" stroke-width="1.8" />
          <text
            class="town-stamp__name"
            :class="{ 'town-stamp__text--joined': !name.spaced }"
            text-anchor="middle"
            :font-size="nameSize"
          >
            <textPath :href="`#${id}-over`" startOffset="50%">{{ name.text }}</textPath>
          </text>
          <text
            class="town-stamp__small"
            :class="{ 'town-stamp__text--joined': !below.spaced }"
            text-anchor="middle"
            :font-size="belowSize"
          >
            <textPath :href="`#${id}-under`" startOffset="50%">{{ below.text }}</textPath>
          </text>
          <path class="town-stamp__star" :d="STAR" transform="translate(-77 4) scale(.9)" />
          <path class="town-stamp__star" :d="STAR" transform="translate(77 4) scale(.9)" />
          <path v-if="outline" class="town-stamp__outline" :d="outline" />
          <!-- No boundary on the map: a compass star instead. -->
          <path
            v-else
            class="town-stamp__outline"
            :d="STAR"
            transform="translate(0 -20) scale(3.4)"
          />
        </g>
      </g>
      <!-- Not worn: the spots would read as marks in the date. -->
      <g :transform="cameBack ? 'scale(.93)' : undefined">
        <rect class="town-stamp__band" x="-104" y="21" width="208" height="29" rx="3" />
        <text class="town-stamp__date" text-anchor="middle" y="42.5" font-size="19.5">
          {{ date }}
        </text>
      </g>
      <g v-if="cameBack" transform="translate(85 -84)">
        <circle class="town-stamp__count-edge" r="27" />
        <circle class="town-stamp__star" r="22.5" />
        <text
          class="town-stamp__count"
          text-anchor="middle"
          y="7"
          :font-size="town.visits > 99 ? 14 : 19"
        >
          {{ town.visits }}×
        </text>
      </g>
    </g>

    <g v-else :transform="`rotate(${tilt / 2})`">
      <g :mask="`url(#${id}-worn)`">
        <path
          class="town-stamp__line town-stamp__line--tinted"
          d="M-92 -46H92L108 -30V30L92 46H-92L-108 30V-30Z"
          stroke-width="3.5"
        />
        <path class="town-stamp__line" d="M-86 -22H-18M18 -22H86" stroke-width="1.8" />
        <path
          class="town-stamp__line town-stamp__line--arrow"
          d="M-12 -22H10M3 -29L11 -22L3 -15"
          stroke-width="4"
        />
        <text class="town-stamp__small" text-anchor="middle" x="-52" y="-28.5" font-size="11">
          {{ town.countryCode }}
        </text>
        <text class="town-stamp__small" text-anchor="middle" x="52" y="-28.5" font-size="11">
          {{ code }}
        </text>
        <text
          class="town-stamp__name"
          :class="{ 'town-stamp__text--joined': !name.spaced }"
          text-anchor="middle"
          y="12"
          :font-size="passageSize"
        >
          {{ name.text }}
        </text>
        <text class="town-stamp__small" text-anchor="middle" y="34" font-size="13.5">
          {{ date }}
        </text>
      </g>
    </g>
  </svg>
</template>
