<script setup lang="ts">
import { nextTick, ref, shallowRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useSettingsDialog } from '@/composables/useSettingsDialog'
import type SettingsModalComponent from './settings/SettingsModal.vue'

const { t } = useI18n()
// Opened from this button, or from elsewhere (the account dialog) through the shared state.
const dialog = useSettingsDialog()

// The settings modal would otherwise ship with the menu on every page, for a dialog most visits
// never open. It loads on first use instead.
const settingsModal = shallowRef<typeof SettingsModalComponent | null>(null)
const shown = ref(false)

watch(
  dialog.isOpen,
  async (open) => {
    if (open && !settingsModal.value) {
      settingsModal.value = (await import('./settings/SettingsModal.vue')).default
      // Mount it closed first: its transition only plays for a change of `open`, not for a
      // dialog that arrives already open.
      await nextTick()
    }
    shown.value = open
  },
  { immediate: true },
)
</script>

<template>
  <button type="button" class="sidebar-action sidebar-settings-btn" @click="dialog.open()">
    <font-awesome-icon icon="gear" aria-hidden="true" />
    <span>{{ t('settings.title') }}</span>
  </button>

  <component
    :is="settingsModal"
    v-if="settingsModal"
    :open="shown"
    :initial-tab="dialog.tab.value"
    @close="dialog.close()"
  />
</template>
