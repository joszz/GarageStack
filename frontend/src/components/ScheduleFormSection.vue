<script setup lang="ts">
import { useI18n } from 'vue-i18n'
import type { CommandOutcome, PendingState } from '@/composables/useVehicleCommand'
import CommandButton from './CommandButton.vue'
import CommandFeedback from './CommandFeedback.vue'

// The frame of a form that changes a schedule on the car: its fields in the slot, then the save
// button and how the last save went.
defineProps<{
  command: string
  /** Whether there is a car and a change to send it. */
  canSave: boolean
  pending: PendingState | null
  sending: boolean
  lastResult: CommandOutcome | null
}>()

defineEmits<{ save: [] }>()

const { t } = useI18n()
</script>

<template>
  <div class="detail-modal__section">
    <div class="detail-modal__section-title">{{ t('control.changeSchedule') }}</div>
    <div class="form-stack">
      <slot />
      <CommandButton
        class="btn-primary"
        :pending="pending !== null"
        :sending="sending"
        :disabled="!canSave"
        icon="check"
        :label="t('control.saveSchedule')"
        @click="$emit('save')"
      />
    </div>
    <CommandFeedback :command="command" :pending="pending" :last-result="lastResult" />
  </div>
</template>
