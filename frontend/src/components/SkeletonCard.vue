<script setup lang="ts">
defineProps<{
  icon?: string
}>()
</script>

<template>
  <div class="status-card">
    <div class="status-card__icon">
      <font-awesome-icon v-if="icon" :icon="icon" />
      <span v-else class="skeleton skeleton--icon"></span>
    </div>
    <div class="status-card__body">
      <span class="skeleton skeleton--text-lg card-skel__label">&nbsp;</span>
      <span class="skeleton skeleton--text-sm card-skel__value">&nbsp;</span>
    </div>
  </div>
</template>
