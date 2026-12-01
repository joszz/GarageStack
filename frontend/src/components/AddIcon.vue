<script setup lang="ts">
// An add button's icon that says what it adds: the thing's own icon with a small plus on its
// corner. Two add buttons side by side (the planner's, in a phone's top bar) are told apart by it.

defineProps<{ icon: string }>()
</script>

<template>
  <span class="add-icon" aria-hidden="true">
    <font-awesome-icon :icon="icon" />
    <font-awesome-icon icon="plus" class="add-icon__plus" />
  </span>
</template>
