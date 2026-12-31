<script setup lang="ts">
import {
  LIT_WINDOWS,
  SKY_SIZE,
  SKYLINE_HEIGHT,
  SKYLINE_PATH,
  SKYLINE_WIDTH,
  STARRY_SKY,
} from '@/themes/fireworks/sky'

// The night the fireworks go off in: stars, and a town along the bottom of the page.
defineProps<{ twinkling: boolean }>()

// They twinkle by the group, each group in its own time: far less work than star by star.
const GROUPS = 3
const starGroups = Array.from({ length: GROUPS }, (_, group) =>
  STARRY_SKY.filter((_, i) => i % GROUPS === group),
)
</script>

<template>
  <div class="night-sky" :class="{ 'night-sky--twinkling': twinkling }" aria-hidden="true">
    <svg
      v-for="(stars, group) in starGroups"
      :key="group"
      class="night-sky__stars"
      :class="`night-sky__stars--${group}`"
      :viewBox="`0 0 ${SKY_SIZE} ${SKY_SIZE}`"
      preserveAspectRatio="xMidYMid slice"
      focusable="false"
    >
      <circle v-for="{ x, y, r } in stars" :key="`${x},${y}`" :cx="x" :cy="y" :r="r" />
    </svg>
    <svg
      class="night-sky__town"
      :viewBox="`0 0 ${SKYLINE_WIDTH} ${SKYLINE_HEIGHT}`"
      preserveAspectRatio="xMidYMax slice"
      focusable="false"
    >
      <path class="night-sky__buildings" :d="SKYLINE_PATH" />
      <rect
        v-for="{ x, y } in LIT_WINDOWS"
        :key="`${x},${y}`"
        class="night-sky__window"
        :x="x"
        :y="y"
        width="4"
        height="6"
      />
    </svg>
  </div>
</template>
