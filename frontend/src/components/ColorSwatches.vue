<script setup lang="ts">
// A row of colour swatches to choose one from: the car's paint and the account's avatar. Each is
// a round button showing its paint, split diagonally for a pair, with an icon for one that does
// more than paint (automatic, or the user's own colour). Without a paint it shows every colour at
// once: the user's own, before one is picked.

export interface SwatchChoice {
  id: string
  label: string
  /** The paint shown: one colour, or a pair split diagonally. None shows a rainbow. */
  paint?: { primary: string; secondary?: string } | null
  icon?: string
}

defineProps<{
  choices: readonly SwatchChoice[]
  chosen: string
  /** What the row chooses, for screen readers. */
  label: string
}>()

const emit = defineEmits<{ choose: [id: string] }>()
</script>

<template>
  <div class="car-color-swatches" role="group" :aria-label="label">
    <button
      v-for="choice in choices"
      :key="choice.id"
      type="button"
      class="car-color-swatch"
      :class="{
        'car-color-swatch--active': chosen === choice.id,
        'car-color-swatch--unset': !choice.paint,
      }"
      :title="choice.label"
      :aria-label="choice.label"
      :aria-pressed="chosen === choice.id"
      :style="
        choice.paint
          ? {
              '--swatch-p': choice.paint.primary,
              '--swatch-s': choice.paint.secondary ?? choice.paint.primary,
            }
          : undefined
      "
      @click="emit('choose', choice.id)"
    >
      <font-awesome-icon v-if="choice.icon" :icon="choice.icon" class="car-color-swatch__icon" />
    </button>
  </div>
</template>
