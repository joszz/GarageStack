<script setup lang="ts">
defineProps<{
  label: string
  desc?: string
  inputId?: string
  /** FontAwesome icon shown before the label. */
  icon?: string
  disabled?: boolean
}>()

const model = defineModel<boolean>({ default: false })
</script>

<template>
  <div class="settings-toggle">
    <div class="settings-toggle__info">
      <slot name="label">
        <span class="settings-toggle__label">
          <font-awesome-icon v-if="icon" :icon="icon" class="settings-toggle__icon" />
          {{ label }}
        </span>
      </slot>
      <span v-if="desc" class="settings-toggle__desc text-muted">{{ desc }}</span>
      <!-- What the setting has to say after a change: saved, or why it was not. -->
      <slot name="note" />
    </div>
    <div class="settings-toggle__control">
      <slot name="control">
        <div class="form-check form-switch">
          <input
            :id="inputId"
            v-model="model"
            class="form-check-input"
            type="checkbox"
            role="switch"
            :aria-label="label"
            :disabled="disabled"
          />
        </div>
      </slot>
    </div>
  </div>
</template>
