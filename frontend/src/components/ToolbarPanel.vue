<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import DetailModal from './DetailModal.vue'
import CountBadge from './CountBadge.vue'

/**
 * A view-header button that opens a modal of settings rows. Defaults to the filters button every
 * view had; a title and icon turn it into any other panel, such as the map's layer switcher, and
 * the navigation slot puts tabs in its header (SettingsTabs).
 *
 * @param count How many of the panel's settings are doing something right now, shown as a badge
 *   on the button so the panel does not have to be opened to find out. Hidden when zero.
 * @param variant `map-control` draws the button as one of the map's own buttons, an icon beside
 *   the zoom control, rather than a header button with its label.
 */
const props = defineProps<{
  title?: string
  icon?: string
  count?: number
  variant?: 'button' | 'map-control'
}>()

const { t } = useI18n()
const isOpen = ref(false)

const label = computed(() => props.title ?? t('common.filters'))
const iconName = computed(() => props.icon ?? 'sliders')
const activeCount = computed(() => props.count ?? 0)

// The badge is a glyph, so the count reaches a screen reader through the button's own name
// rather than as a number read out after it with nothing to attach it to.
const buttonLabel = computed(() =>
  activeCount.value > 0
    ? t('common.panelWithCount', { label: label.value, n: activeCount.value })
    : label.value,
)
</script>

<template>
  <div>
    <button
      v-if="variant === 'map-control'"
      type="button"
      class="map-control-btn toolbar-panel__btn"
      aria-haspopup="dialog"
      :aria-label="buttonLabel"
      :title="label"
      @click="isOpen = true"
    >
      <font-awesome-icon :icon="iconName" />
      <CountBadge :count="activeCount" corner class="toolbar-panel__count" />
    </button>
    <button
      v-else
      class="btn btn-outline-secondary toolbar-panel__btn"
      :aria-label="buttonLabel"
      :title="label"
      @click="isOpen = true"
    >
      <font-awesome-icon :icon="iconName" /><span class="btn__label">{{ label }}</span>
      <CountBadge :count="activeCount" corner class="toolbar-panel__count" />
    </button>
    <!-- Tabs for a panel with too many settings for one list, such as the map's layers; each of
         its panels is a list of its own. Two modals rather than a navigation slot behind a v-if:
         a conditional slot has Vue rebuild the panel on every change, taking the focus off the
         switch just pressed. -->
    <DetailModal v-if="$slots.navigation" :open="isOpen" :title="label" @close="isOpen = false">
      <template #navigation>
        <slot name="navigation" />
      </template>
      <slot />
    </DetailModal>
    <DetailModal v-else :open="isOpen" :title="label" @close="isOpen = false">
      <div class="settings-toggles">
        <slot />
      </div>
    </DetailModal>
  </div>
</template>
