<script setup lang="ts">
defineProps<{
  /** Null (not known yet) shows as off, and switching it turns it on. */
  modelValue: boolean | null
  icon: string
  label: string
  disabled?: boolean
}>()

// Not defineModel: what comes in can be null, what goes out never is.
const emit = defineEmits<{ 'update:modelValue': [value: boolean] }>()
</script>

<template>
  <div class="detail-list__item detail-list__item--control">
    <font-awesome-icon :icon="icon" class="detail-list__item-icon" />
    <span class="detail-list__item-label">{{ label }}</span>
    <div class="form-check form-switch">
      <input
        class="form-check-input"
        type="checkbox"
        role="switch"
        :checked="modelValue === true"
        :disabled="disabled"
        :aria-label="label"
        @change="emit('update:modelValue', !modelValue)"
      />
    </div>
  </div>
</template>
