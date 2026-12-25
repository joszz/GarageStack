<script setup lang="ts">
import { computed, type VNode } from 'vue'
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

// The windows lie under the doors. An open door takes its window along, so it is lit up there.
const layers = computed(() => {
  const nameOf = (id: string) => props.open?.[id as CarOpening]
  const parts = Object.entries(CAR_DRAWINGS[props.model].openings)
  return {
    windows: parts
      .filter(([id]) => id.startsWith('window'))
      .map(([id, art]) => ({
        id,
        art,
        title: nameOf(id.replace('window', 'door')) ? undefined : nameOf(id),
        windowOpen: false,
      })),
    panels: parts
      .filter(([id]) => !id.startsWith('window'))
      .map(([id, art]) => ({
        id,
        art,
        title: nameOf(id),
        windowOpen: id.startsWith('door') && !!nameOf(id.replace('door', 'window')),
      })),
  }
})

/** Has the open windows glow as one, however far apart they were opened. */
function glowInStep({ el }: VNode) {
  for (const animation of (el as Element).getAnimations?.({ subtree: true }) ?? []) {
    if (animation instanceof CSSAnimation) animation.startTime = 0
  }
}
</script>

<template>
  <svg :viewBox="CAR_DRAWINGS[model].viewBox">
    <g v-html="markup" />
    <g v-for="(parts, layer) in layers" :key="layer" :class="`car-${layer}`">
      <Transition
        v-for="{ id, art, title, windowOpen } in parts"
        :key="id"
        name="car-opening"
        :duration="SWING_MS"
      >
        <g
          v-if="title"
          class="car-opening"
          :class="[`car-opening--${id}`, { 'car-opening--window-open': windowOpen }]"
          @vue:mounted="glowInStep"
        >
          <title>{{ title }}</title>
          <g v-html="art" />
        </g>
      </Transition>
    </g>
  </svg>
</template>
