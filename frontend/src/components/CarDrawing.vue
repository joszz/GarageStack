<script setup lang="ts">
import { computed } from 'vue'
import { CAR_DRAWINGS, carMarkup } from '@/assets/cars'
import type { CarModelId } from '@/stores/settingsShared'
import { useVehicleStore } from '@/stores/vehicle'

// One of the app's cars from above, as an SVG that stands alone or goes inside another. Its size and
// place come from the parent; its paints from the document (see settingsUi), and whether it has a
// sunroof from the car on screen.
const props = defineProps<{ model: CarModelId }>()

const vehicleStore = useVehicleStore()
const markup = computed(() =>
  carMarkup(CAR_DRAWINGS[props.model], vehicleStore.activeVehicle?.hasSunroof ?? false),
)
</script>

<template>
  <svg :viewBox="CAR_DRAWINGS[model].viewBox" v-html="markup" />
</template>
