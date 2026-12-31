<script setup lang="ts">
import '@/assets/editMode.css'
import { useI18n } from 'vue-i18n'

const { t } = useI18n()

withDefaults(
  defineProps<{
    visible: boolean
    /** The card's name, for the buttons laid over it. */
    label: string
    /** False for a fixed-position slot that is not part of a draggable list, such as the statistics page's per-month table. */
    draggable?: boolean
    /** Picked up with its handle, waiting for the place it goes to. */
    picked?: boolean
  }>(),
  { draggable: true, picked: false },
)

const emit = defineEmits<{
  'toggle-visible': []
  /** The handle pressed rather than dragged. */
  pick: []
  /** An arrow key on the handle: one place back (-1) or on (1). */
  move: [step: -1 | 1]
}>()

const ARROW_STEPS: Record<string, -1 | 1 | undefined> = {
  ArrowLeft: -1,
  ArrowUp: -1,
  ArrowRight: 1,
  ArrowDown: 1,
}

function onHandleKey(event: KeyboardEvent) {
  const step = ARROW_STEPS[event.key]
  if (step) emit('move', step)
  else if (event.key === 'Enter' || event.key === ' ') emit('pick')
  else return
  event.preventDefault()
}
</script>

<template>
  <div class="card-slot" :class="{ 'card-slot--hidden': !visible }">
    <!-- Not a button element: Firefox starts no drag on one. -->
    <div
      v-if="draggable"
      class="card-slot__handle"
      :class="{ 'card-slot__handle--picked': picked }"
      role="button"
      tabindex="0"
      :aria-pressed="picked"
      :aria-label="t('dashboard.moveCard', { card: label })"
      :title="t('dashboard.moveCardHint')"
      @click="emit('pick')"
      @keydown="onHandleKey"
    >
      <font-awesome-icon icon="grip-lines" />
    </div>
    <!-- What the card opens waits until editing is done, for a key as for a tap. -->
    <div class="card-slot__content" inert>
      <slot />
    </div>
    <button
      class="card-slot__badge"
      :class="visible ? 'card-slot__badge--hide' : 'card-slot__badge--show'"
      :aria-label="
        visible
          ? t('dashboard.hideCard', { card: label })
          : t('dashboard.showCard', { card: label })
      "
      @click.stop="emit('toggle-visible')"
    >
      <font-awesome-icon :icon="visible ? 'xmark' : 'plus'" />
    </button>
  </div>
</template>
