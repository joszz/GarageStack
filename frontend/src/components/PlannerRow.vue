<script setup lang="ts">
// One line of a planner panel: a tile on the left (a date or an icon), what it is about, and what
// can be done with it on the right. A row that opens something is a button over its whole surface;
// a control in the trailing slot stays above it, so it is used without opening the row.

defineProps<{
  /** Whether choosing the row opens something; otherwise it is a plain line. */
  opens?: boolean
  /** Switched off: there, but not counting. */
  off?: boolean
  /** Wants a look: its tile stands out. */
  warns?: boolean
}>()

const emit = defineEmits<{ open: [] }>()
</script>

<template>
  <li
    class="planner-row"
    :class="{
      'planner-row--opens': opens,
      'planner-row--off': off,
      'planner-row--warns': warns,
    }"
  >
    <component
      :is="opens ? 'button' : 'div'"
      :type="opens ? 'button' : undefined"
      class="planner-row__main"
      @click="opens && emit('open')"
    >
      <span class="planner-row__tile"><slot name="tile" /></span>
      <span class="planner-row__body"><slot /></span>
    </component>
    <div v-if="$slots.trailing" class="planner-row__trailing"><slot name="trailing" /></div>
    <font-awesome-icon
      v-if="opens"
      icon="chevron-right"
      class="planner-row__chevron"
      aria-hidden="true"
    />
  </li>
</template>
