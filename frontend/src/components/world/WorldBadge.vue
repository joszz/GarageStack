<script setup lang="ts">
import { computed } from 'vue'
import type { WorldFeat } from '@/services/worldApi'
import { useWorldText } from '@/composables/useWorldText'
import { BADGE_PICTURES, badgeOf, fitLetters } from '@/utils/worldArt'

// A badge: its picture, an enamel pin from assets/world/badges, with the ribbon drawn over it, as
// what the ribbon says goes by the car, the language and the units. The size comes from the parent.
const props = defineProps<{ feat: WorldFeat }>()

const { ribbon } = useWorldText()

const badge = computed(() => badgeOf(props.feat))
const label = computed(() => ribbon(props.feat).toLocaleUpperCase())

// A shield is widest above its point, so its ribbon hangs a little higher.
const top = computed(() => (badge.value.startsWith('distance') ? 52 : 58))
const half = computed(() => Math.max(58, Math.min(84, [...label.value].length * 6.1 + 22)))
const letters = computed(() => fitLetters(label.value, half.value * 2 - 14, 19, 11))

const tails = computed(() => {
  const [w, y] = [half.value, top.value]
  return (
    `M${4 - w} ${y + 7}H${-w - 14}L${-w - 6} ${y + 20}L${-w - 14} ${y + 33}H${12 - w}Z` +
    `M${w - 4} ${y + 7}H${w + 14}L${w + 6} ${y + 20}L${w + 14} ${y + 33}H${w - 12}Z`
  )
})
const band = computed(() => {
  const [w, y] = [half.value, top.value]
  return `M${-w} ${y}Q0 ${y + 9} ${w} ${y}V${y + 27}Q0 ${y + 36} ${-w} ${y + 27}Z`
})
</script>

<template>
  <svg class="world-badge" viewBox="-108 -102 216 229" aria-hidden="true">
    <image :href="BADGE_PICTURES[badge]" x="-108" y="-102" width="216" height="229" />
    <path class="world-badge__tails" :d="tails" />
    <path class="world-badge__band" :d="band" />
    <text
      class="world-badge__label"
      x="0"
      :y="top + 18 + letters * 0.36"
      text-anchor="middle"
      :font-size="letters"
    >
      {{ label }}
    </text>
  </svg>
</template>
