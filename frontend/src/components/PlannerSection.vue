<script setup lang="ts">
// One part of the planner (climate schedules, maintenance): its heading over the cards it holds.
// Adding sits with the page's other buttons, in its header (PlannerView).

defineProps<{
  title: string
  icon: string
}>()
</script>

<template>
  <section class="planner-section">
    <h2 class="planner-section__title">
      <font-awesome-icon :icon="icon" aria-hidden="true" />
      {{ title }}
    </h2>
    <slot />
  </section>
</template>
