<script setup lang="ts">
defineProps<{
  icon?: string
  /** The card has a note under its value. */
  note?: boolean
  /** The card ends in a bar: a share, or a whole in parts. */
  bar?: boolean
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
      <span v-if="note" class="skeleton skeleton--text-md card-skel__note">&nbsp;</span>
      <span v-if="bar" class="skeleton card-skel__bar"></span>
    </div>
  </div>
</template>
