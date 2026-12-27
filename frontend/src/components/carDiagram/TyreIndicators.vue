<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import type { CarDrawing } from '@/assets/cars'
import { useTyreDisplay, type TyrePosition, type TyrePressures } from './useTyreDisplay'

// The coloured line and dot at each wheel, drawn inside the diagram's SVG. The dots sit beside the
// drawn car's own axles, and the lines run from there to the labels, which stay where they are; see
// the ViewBox comment in CarDiagram.vue.
const props = defineProps<{ pressures: TyrePressures; axles: CarDrawing['axles'] }>()

const { t } = useI18n()
const { color, reading } = useTyreDisplay()

const INDICATORS: {
  key: TyrePosition
  axle: keyof CarDrawing['axles']
  x1: number
  x2: number
  y2: number
}[] = [
  { key: 'frontLeft', axle: 'front', x1: 110, x2: 72, y2: 131 },
  { key: 'frontRight', axle: 'front', x1: 230, x2: 268, y2: 131 },
  { key: 'rearLeft', axle: 'rear', x1: 110, x2: 72, y2: 341 },
  { key: 'rearRight', axle: 'rear', x1: 230, x2: 268, y2: 341 },
]

const indicators = computed(() =>
  INDICATORS.map((indicator) => ({
    ...indicator,
    y1: props.axles[indicator.axle],
    value: props.pressures[indicator.key],
  })),
)
</script>

<template>
  <g v-for="tyre in indicators" :key="tyre.key">
    <title>{{ t(`vehicle.diagram.tyrePosition.${tyre.key}`) }}: {{ reading(tyre.value) }}</title>
    <line
      :x1="tyre.x1"
      :y1="tyre.y1"
      :x2="tyre.x2"
      :y2="tyre.y2"
      class="tyre-indicator-line"
      :stroke="color(tyre.value)"
    />
    <circle
      :cx="tyre.x1"
      :cy="tyre.y1"
      r="5"
      class="tyre-indicator-dot"
      :fill="color(tyre.value)"
    />
  </g>
</template>
