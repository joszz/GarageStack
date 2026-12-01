<script setup lang="ts">
import { useConnection } from '@/composables/useConnection'

// One part of the planner (climate schedules, maintenance): its heading and its add button, over
// the cards it holds. Adding needs the server, so the button is not offered without it.

defineProps<{
  title: string
  icon: string
  addLabel: string
  /** False while there is no car to add to yet. */
  canAdd: boolean
}>()

const emit = defineEmits<{ add: [] }>()

const connection = useConnection()
</script>

<template>
  <section class="planner-section">
    <div class="planner-section__header">
      <h2 class="planner-section__title">
        <font-awesome-icon :icon="icon" aria-hidden="true" />
        {{ title }}
      </h2>
      <button
        v-if="connection.reachable"
        type="button"
        class="btn btn-primary btn-sm"
        :disabled="!canAdd"
        @click="emit('add')"
      >
        <font-awesome-icon icon="plus" aria-hidden="true" />
        {{ addLabel }}
      </button>
    </div>
    <slot />
  </section>
</template>
