<script setup lang="ts">
import { defineAsyncComponent, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { useVehicleStore } from '@/stores/vehicle'
import SettingsToggle from '../SettingsToggle.vue'

const DriversModal = defineAsyncComponent(() => import('../DriversModal.vue'))

const { t } = useI18n()
const vehicleStore = useVehicleStore()

const opened = ref(false)
const open = ref(false)

function show() {
  opened.value = true
  open.value = true
}
</script>

<template>
  <SettingsToggle
    class="settings-toggle--select settings-toggle--action"
    :label="t('drivers.title')"
    :desc="t('drivers.settingDesc')"
  >
    <template #control>
      <button
        type="button"
        class="btn btn-outline-secondary"
        :disabled="!vehicleStore.activeVin"
        @click="show"
      >
        <font-awesome-icon icon="user" />
        {{ t('drivers.manage') }}
      </button>
    </template>
  </SettingsToggle>
  <DriversModal v-if="opened" :open="open" :vin="vehicleStore.activeVin" @close="open = false" />
</template>
