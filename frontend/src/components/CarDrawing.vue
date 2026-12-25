<script setup lang="ts">
import { computed } from 'vue'
import { CAR_DRAWINGS, carMarkup, type CarOpening } from '@/assets/cars'
import type { CarModelId } from '@/stores/settingsShared'
import { useVehicleStore } from '@/stores/vehicle'

// One of the app's cars from above, as an SVG that stands alone or goes inside another. Its size and
// place come from the parent; its paints from the document (see settingsUi), and whether it has a
// sunroof from the car on screen.
const props = defineProps<{
  model: CarModelId
  /** What stands open, each by what to call it. A part the model does not have is not drawn. */
  open?: Partial<Record<CarOpening, string>>
}>()

const vehicleStore = useVehicleStore()
const markup = computed(() =>
  carMarkup(CAR_DRAWINGS[props.model], vehicleStore.activeVehicle?.hasSunroof ?? false),
)

// Every part that can open, so each has a transition of its own to swing open and shut with. The
// panels move inside it (.car-panel in carDiagram.css), so how long that takes is told, not measured.
const SWING_MS = 500
const openings = computed(() =>
  Object.entries(CAR_DRAWINGS[props.model].openings).map(([id, art]) => ({
    id,
    art,
    title: props.open?.[id as CarOpening],
  })),
)
</script>

<template>
  <svg :viewBox="CAR_DRAWINGS[model].viewBox">
    <g v-html="markup" />
    <Transition
      v-for="{ id, art, title } in openings"
      :key="id"
      name="car-opening"
      :duration="SWING_MS"
    >
      <g v-if="title" class="car-opening" :class="`car-opening--${id}`">
        <title>{{ title }}</title>
        <g v-html="art" />
      </g>
    </Transition>
  </svg>
</template>
