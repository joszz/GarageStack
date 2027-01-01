<script setup lang="ts">
import { computed, useId, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { CONFIRM_WINDOW_KEYBOARD_MS, useTwoTapConfirm } from '@/composables/useTwoTapConfirm'
import { haptic } from '@/utils/haptics'

// The app's one way to ask before something hard to undo: the first tap turns the button red with
// a short question ("Unlock?"), a second tap within a few seconds goes ahead. The question stays
// about as long as the label, so the button keeps its size in a narrow row. Anything longer that
// is worth knowing first goes in `confirmHint`, on a line of its own while the button waits.
// Without `confirmLabel` it is a plain button that acts at one tap.
defineOptions({ inheritAttrs: false })

const props = defineProps<{
  /** The label at rest. Leave it empty for a button that shows only its icon until it asks. */
  label?: string
  icon?: string
  iconSpin?: boolean
  /** The short question the first tap turns the label into. */
  confirmLabel?: string
  /** What going ahead brings about, shown beside the button while it asks. */
  confirmHint?: string
  /** The name at rest, for a label that leaves out what it acts on (an icon, a row's item). */
  ariaLabel?: string
  /** The name while asking; by default the question and "Tap again to confirm". */
  confirmAriaLabel?: string
}>()

const emit = defineEmits<{ confirm: [] }>()
const { t } = useI18n()
const { armed, tap, disarm } = useTwoTapConfirm()
const hintId = useId()

// A new question means a new action (the car locked meanwhile, say): the first tap was not for it.
watch(() => props.confirmLabel, disarm)

const accessibleName = computed(() =>
  armed.value
    ? (props.confirmAriaLabel ?? t('common.tapAgainToConfirm', { question: props.confirmLabel }))
    : props.ariaLabel,
)

// Enter held down clicks again and again: the repeats would answer the question the first one asked.
function onEnter(event: KeyboardEvent) {
  if (event.repeat) event.preventDefault()
}

function onClick(event: MouseEvent) {
  if (!props.confirmLabel) {
    emit('confirm')
    return
  }
  // The second click of a quick double tap counts 2: it belongs to the tap that armed the button.
  if (armed.value && event.detail > 1) return
  // A click no pointer made, from a key or a screen reader, counts 0.
  if (tap(event.detail === 0 ? CONFIRM_WINDOW_KEYBOARD_MS : undefined)) emit('confirm')
  // The finger covers the question: it is felt that nothing has happened yet.
  else haptic('firm')
}
</script>

<template>
  <button
    v-bind="$attrs"
    type="button"
    class="btn"
    :class="{ 'btn--armed': armed }"
    :aria-label="accessibleName"
    :aria-describedby="armed && confirmHint ? hintId : undefined"
    @click="onClick"
    @keydown.enter="onEnter"
    @blur="disarm"
  >
    <font-awesome-icon v-if="armed" icon="triangle-exclamation" />
    <font-awesome-icon v-else-if="icon" :icon="icon" :spin="iconSpin" />
    {{ armed ? confirmLabel : label }}
  </button>
  <span v-if="armed && confirmHint" :id="hintId" class="confirm-hint">{{ confirmHint }}</span>
  <!-- A screen reader does not read out by itself that the button it is on changed its name. -->
  <span class="visually-hidden" role="status">{{ armed ? accessibleName : '' }}</span>
</template>
