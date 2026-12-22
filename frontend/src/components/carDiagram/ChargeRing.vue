<script setup lang="ts">
import { computed } from 'vue'
import {
  CHARGE_RING,
  CHARGE_RING_VIEWBOX,
  dialArcLength,
  dialArcPath,
  dialDashOffset,
} from './gaugeDial'

// The charge drawn around the car while it is plugged in, as the road is while it drives: the ring
// fills by how far the battery is towards the level the charge stops at, so a full ring is a charge
// that is done. Without a level there is only the track. It lies behind the diagram and takes no
// room of its own, so nothing moves when it comes or goes; the stylesheet sizes it around the tyre
// labels.
//
// While charging, a lighter band runs from the level along the empty part of the ring to where the
// charge stops, fades and starts again: the battery filling up. SMIL rather than CSS, as its ends
// depend on the level; the stylesheet leaves it out for anyone who asks for less motion.
const props = defineProps<{ progress: number | null; charging: boolean }>()

const path = dialArcPath(CHARGE_RING)
const length = dialArcLength(CHARGE_RING)
const offset = computed(() => dialDashOffset(CHARGE_RING, props.progress ?? 0))

// The band's start and length in hundredths of the ring (the path's own length is set to 100), or
// null when there is no level, nothing left to fill, or no charge running.
const sweep = computed(() => {
  const { progress, charging } = props
  if (!charging || progress === null || progress >= 1) return null
  const start = Math.max(0, progress) * 100
  return { offset: -start, to: `0 100;${100 - start} 100` }
})
</script>

<template>
  <svg :viewBox="CHARGE_RING_VIEWBOX" class="charge-ring" aria-hidden="true">
    <path :d="path" class="charge-ring__track" />
    <path
      v-if="sweep"
      :d="path"
      pathLength="100"
      class="charge-ring__sweep"
      stroke-dasharray="0 100"
      :stroke-dashoffset="sweep.offset"
    >
      <animate
        attributeName="stroke-dasharray"
        :values="sweep.to"
        dur="2.4s"
        repeatCount="indefinite"
      />
      <animate
        attributeName="opacity"
        values="0.7;0.7;0"
        keyTimes="0;0.75;1"
        dur="2.4s"
        repeatCount="indefinite"
      />
    </path>
    <path
      v-if="progress !== null"
      :d="path"
      class="charge-ring__progress"
      :stroke-dasharray="length"
      :stroke-dashoffset="offset"
    />
  </svg>
</template>
