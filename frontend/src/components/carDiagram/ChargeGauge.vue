<script setup lang="ts">
import { computed } from 'vue'
import { measureText } from '@/composables/useChargeSession'
import type { ChargingNow } from '@/composables/useChargingNow'
import { DIAL_ARC_LENGTH, DIAL_ARC_PATH, DIAL_VIEWBOX, dialDashOffset } from './gaugeDial'

// The charge on the overview's dial, where the speedometer sits while driving. The arc is how far
// the battery is towards the level the charge stops at, so a full dial is a charge that is done.
// In the middle the time left, with the power under it; without a time, the power alone. AC or DC
// sits in the dial's open bottom, where the speedometer has its unit. A charge that has stopped
// shows why instead: done, or waiting. Tapping it opens the details.
const props = defineProps<{ charge: ChargingNow; label: string }>()
defineEmits<{ select: [] }>()

const ICONS = { charging: 'bolt', complete: 'check', idle: 'hourglass-half' } as const

const progressOffset = computed(() => dialDashOffset(props.charge.progress ?? 0))

// The big figure and the small one under it, or null to show the state's icon.
const figures = computed(() => {
  const { remaining, power } = props.charge
  if (remaining) return { value: remaining, under: power ? measureText(power) : null }
  if (power) return { value: power.value, under: power.unit }
  return null
})
</script>

<template>
  <button
    type="button"
    class="charge-gauge"
    :aria-label="label"
    :title="label"
    @click="$emit('select')"
  >
    <svg :viewBox="DIAL_VIEWBOX" class="charge-gauge__svg" aria-hidden="true">
      <path :d="DIAL_ARC_PATH" class="speed-gauge__track" />
      <path
        v-if="charge.progress !== null"
        :d="DIAL_ARC_PATH"
        class="charge-gauge__progress"
        :stroke-dasharray="DIAL_ARC_LENGTH"
        :stroke-dashoffset="progressOffset"
      />
      <template v-if="figures">
        <text
          x="50"
          y="56"
          text-anchor="middle"
          class="speed-gauge__value charge-gauge__value"
          :class="{ 'charge-gauge__value--long': figures.value.length > 4 }"
        >
          {{ figures.value }}
        </text>
        <text v-if="figures.under" x="50" y="70" text-anchor="middle" class="charge-gauge__unit">
          {{ figures.under }}
        </text>
      </template>
      <text v-if="charge.kind" x="50" y="88" text-anchor="middle" class="charge-gauge__kind">
        {{ charge.kind }}
      </text>
    </svg>
    <font-awesome-icon
      v-if="!figures"
      :icon="ICONS[charge.state]"
      class="charge-gauge__icon"
      aria-hidden="true"
    />
  </button>
</template>
