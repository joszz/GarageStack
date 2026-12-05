<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import ConfirmButton from './ConfirmButton.vue'
import { useConnection } from '@/composables/useConnection'

const { t } = useI18n()
// No command reaches the car without the server, so the button is not offered meanwhile.
const connection = useConnection()

const props = withDefaults(
  defineProps<{
    /** Whether a prior send for this command is still awaiting vehicle confirmation. */
    pending: boolean
    /** Whether the send request itself is currently in flight. */
    sending: boolean
    /** Extra condition to disable the button beyond sending/pending (e.g. no VIN yet). */
    disabled?: boolean
    /** Idle-state icon. Omit for no icon in any state but the warning while it asks. */
    icon?: string
    label: string
    /** Set false when several buttons share one command key, so pending doesn't blank every label. */
    showPendingLabel?: boolean
    /**
     * For a command someone could misuse with a phone left unlocked (opening the boot): the short
     * question the first tap turns the label into, and a second tap within a few seconds sends.
     */
    confirmLabel?: string
  }>(),
  { disabled: false, showPendingLabel: true, confirmLabel: undefined },
)

const emit = defineEmits<{ click: [] }>()

// The icon tells sending and waiting apart; a button without one shows none in any state.
const shownIcon = computed(
  () => props.icon && (props.sending ? 'spinner' : props.pending ? 'clock' : props.icon),
)
</script>

<template>
  <ConfirmButton
    v-if="connection.reachable"
    :class="{ 'btn--pending': pending }"
    :disabled="sending || pending || disabled"
    :icon="shownIcon"
    :icon-spin="sending"
    :label="pending && showPendingLabel ? t('control.pending') : label"
    :confirm-label="confirmLabel"
    @confirm="emit('click')"
  />
</template>
