<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { useUnits } from '@/composables/useUnits'
import {
  DIAL_VIEWBOX,
  GAUGE_DIAL,
  dialArcLength,
  dialArcPath,
  dialBearing,
  dialDashOffset,
} from './gaugeDial'

// A speedometer on the overview's dial, with the needle sweeping from standing still to
// MAX_SPEED_KMH through the top.
const props = defineProps<{ speedKmh: number }>()

const { t } = useI18n()
const units = useUnits()

const MAX_SPEED_KMH = 200

const speedMeasure = computed(() => units.value.measure('speed', props.speedKmh)!)
const speedFraction = computed(() => props.speedKmh / MAX_SPEED_KMH)
const needleRotation = computed(() => dialBearing(speedFraction.value))
const gaugeDashOffset = computed(() => dialDashOffset(GAUGE_DIAL, speedFraction.value))
const arcPath = dialArcPath(GAUGE_DIAL)
const arcLength = dialArcLength(GAUGE_DIAL)

const gaugeBand = computed(() => {
  if (props.speedKmh >= 140) return 'speed-gauge__progress--very-fast'
  if (props.speedKmh >= 100) return 'speed-gauge__progress--fast'
  return null
})

const label = computed(
  () => `${t('vehicle.speed')}: ${speedMeasure.value.value} ${speedMeasure.value.unit}`,
)
</script>

<template>
  <div class="speed-gauge" role="img" :aria-label="label" :title="label">
    <svg :viewBox="DIAL_VIEWBOX" class="speed-gauge__svg">
      <circle :cx="GAUGE_DIAL.cx" :cy="GAUGE_DIAL.cy" r="43" class="speed-gauge__plate" />
      <path :d="arcPath" class="speed-gauge__track" />
      <path
        :d="arcPath"
        class="speed-gauge__progress"
        :class="gaugeBand"
        :stroke-dasharray="arcLength"
        :stroke-dashoffset="gaugeDashOffset"
      />
      <line
        x1="50"
        y1="48"
        x2="50"
        y2="20"
        class="speed-gauge__needle"
        :style="{ transform: `rotate(${needleRotation}deg)` }"
      />
      <circle cx="50" cy="48" r="3" class="speed-gauge__pivot" />
      <text x="50" y="64" text-anchor="middle" class="speed-gauge__value">
        {{ speedMeasure.value }}
      </text>
      <text x="50" y="78" text-anchor="middle" class="speed-gauge__unit">
        {{ speedMeasure.unit }}
      </text>
    </svg>
  </div>
</template>
