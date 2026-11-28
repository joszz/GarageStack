<script setup lang="ts">
import { nextTick, shallowRef } from 'vue'
import { useI18n } from 'vue-i18n'
import { useModal } from '@/composables/useModal'
import type SettingsModalComponent from './settings/SettingsModal.vue'

const { t } = useI18n()
const { isOpen: modalOpen, open: showModal, close: closeModal } = useModal()

// The settings modal would otherwise ship with the menu on every page, for a dialog most visits
// never open. It loads on first use instead.
const settingsModal = shallowRef<typeof SettingsModalComponent | null>(null)

async function openModal() {
  if (!settingsModal.value) {
    settingsModal.value = (await import('./settings/SettingsModal.vue')).default
    // Mount it closed first: its transition only plays for a change of `open`, not for a
    // dialog that arrives already open.
    await nextTick()
  }
  showModal()
}
</script>

<template>
  <button type="button" class="sidebar-action sidebar-settings-btn" @click="openModal">
    <font-awesome-icon icon="gear" aria-hidden="true" />
    <span>{{ t('settings.title') }}</span>
  </button>

  <component :is="settingsModal" v-if="settingsModal" :open="modalOpen" @close="closeModal" />
</template>
