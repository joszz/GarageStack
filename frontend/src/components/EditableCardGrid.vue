<script setup lang="ts" generic="T extends { id: string; visible: boolean }">
import { nextTick, ref, useTemplateRef } from 'vue'
import { useI18n } from 'vue-i18n'
import { VueDraggable } from 'vue-draggable-plus'
import EditableCardSlot from './EditableCardSlot.vue'
import { haptic } from '@/utils/haptics'

// The edit-mode grid the dashboard and statistics views share: cards dragged by their handle,
// each with a badge to hide or show it. The grid's own layout class comes from the caller.
// Without dragging, the handle's arrow keys move a card, and pressing one handle and then another
// puts the first card in the second one's place.
defineOptions({ inheritAttrs: false })

const items = defineModel<T[]>({ required: true })

const props = defineProps<{
  /** The card's name, for the buttons on it and for what is announced. */
  labelOf: (item: T) => string
  /** Class for each card's slot, e.g. to size chart slots, or a function giving each its own. */
  slotClass?: string | ((item: T) => string)
  /** Cards that do not apply to this car stay in the list but out of sight. */
  isShown?: (item: T) => boolean
}>()

defineEmits<{ 'toggle-visible': [item: T] }>()

defineSlots<{ default(props: { item: T }): unknown }>()

const { t } = useI18n()
const root = useTemplateRef<HTMLElement>('root')
const pickedId = ref<string | null>(null)
/** What just happened, for a screen reader. */
const news = ref('')

const isShown = (item: T) => props.isShown?.(item) ?? true

/** Puts the card in another's place, the ones between moving up. */
async function moveTo(item: T, target: T) {
  const list = [...items.value]
  const from = list.findIndex(({ id }) => id === item.id)
  const to = list.findIndex(({ id }) => id === target.id)
  if (from === -1 || to === -1) return
  list.splice(to, 0, ...list.splice(from, 1))
  items.value = list
  const shown = list.filter(isShown)
  news.value = t('dashboard.cardMoved', {
    card: props.labelOf(item),
    place: shown.findIndex(({ id }) => id === item.id) + 1,
    total: shown.length,
  })
  // Moving an element in the page takes the focus off it.
  await nextTick()
  root.value
    ?.querySelector<HTMLElement>(`[data-card="${CSS.escape(item.id)}"] .card-slot__handle`)
    ?.focus()
}

/** One place back or on, past the cards that are out of sight. */
function step(item: T, by: -1 | 1) {
  const shown = items.value.filter(isShown)
  const target = shown[shown.findIndex(({ id }) => id === item.id) + by]
  if (target) void moveTo(item, target)
}

function pick(item: T) {
  const picked = items.value.find(({ id }) => id === pickedId.value)
  pickedId.value = picked ? null : item.id
  if (!picked) news.value = t('dashboard.cardPicked', { card: props.labelOf(item) })
  else if (picked.id !== item.id) void moveTo(picked, item)
  else news.value = ''
}
</script>

<template>
  <!-- Takes no room itself: the grid lies in the page as if it were not there. -->
  <div ref="root" class="card-grid-editor">
    <VueDraggable
      v-model="items"
      v-bind="$attrs"
      :animation="200"
      ghost-class="card-slot--ghost"
      chosen-class="card-slot--chosen"
      handle=".card-slot__handle"
      @start="haptic('tick')"
      @change="haptic('tick')"
      @end="haptic('tick')"
    >
      <EditableCardSlot
        v-for="item in items"
        v-show="isShown(item)"
        :key="item.id"
        :class="typeof slotClass === 'function' ? slotClass(item) : slotClass"
        :data-card="item.id"
        :label="labelOf(item)"
        :picked="pickedId === item.id"
        :visible="item.visible"
        @toggle-visible="$emit('toggle-visible', item)"
        @pick="pick(item)"
        @move="step(item, $event)"
      >
        <slot :item="item" />
      </EditableCardSlot>
    </VueDraggable>
    <span class="visually-hidden" role="status">{{ news }}</span>
  </div>
</template>
