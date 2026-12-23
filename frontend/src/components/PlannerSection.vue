<script setup lang="ts">
// One panel of the planner (coming up, climate schedules, maintenance): its heading over the rows
// it holds, with a word about them all beside it.
// Adding sits with the page's other buttons, in its header (PlannerView).
import { useId } from 'vue'

defineProps<{
  title: string
  icon: string
  /** A few words on the right of the heading, such as how many schedules are on. */
  summary?: string
}>()

const headingId = useId()
</script>

<template>
  <section class="planner-section" :aria-labelledby="headingId">
    <header class="planner-section__header">
      <h2 :id="headingId" class="planner-section__title">
        <font-awesome-icon :icon="icon" class="planner-section__icon" aria-hidden="true" />
        {{ title }}
      </h2>
      <span v-if="summary" class="planner-section__summary">{{ summary }}</span>
    </header>
    <slot />
  </section>
</template>
