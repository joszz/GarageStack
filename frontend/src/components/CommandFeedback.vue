<script setup lang="ts">
import { useI18n } from 'vue-i18n'
import type { CommandOutcome, PendingState } from '@/composables/useVehicleCommand'
import CommandFailure from './CommandFailure.vue'

// The line under a command's controls. While it is pending, how far it got: sent and waiting for
// the car, or carried out by the car and waiting for its new status to arrive. After, why the last
// try of this command failed, or that the car never answered, which need not mean it did nothing.
defineProps<{
  command: string
  pending: PendingState | null
  lastResult: CommandOutcome | null
}>()

const { t } = useI18n()
</script>

<template>
  <div v-if="pending" class="detail-list__feedback text-info" role="status">
    <font-awesome-icon :icon="pending === 'accepted' ? 'check' : 'clock'" />
    {{ pending === 'accepted' ? t('control.accepted') : t('control.pending') }}
  </div>
  <div
    v-else-if="lastResult?.key === command && lastResult.noAnswer"
    class="detail-list__feedback text-warning"
    role="status"
  >
    <font-awesome-icon icon="triangle-exclamation" />
    {{ t('control.noAnswer') }}
  </div>
  <CommandFailure
    v-else-if="lastResult?.key === command && !lastResult.ok"
    class="detail-list__feedback"
    :detail="lastResult.detail"
  />
</template>
