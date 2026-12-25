<script setup lang="ts">
import { useI18n } from 'vue-i18n'
import { CAR_MODEL_IDS } from '@/stores/settingsShared'
import { useUiSettingsStore } from '@/stores/settingsUi'
import CarDrawing from '../CarDrawing.vue'
import SettingsToggle from '../SettingsToggle.vue'

// Which car the dashboard and the map draw: each one shown in the paints the car has now.

const { t } = useI18n()
const settings = useUiSettingsStore()
</script>

<template>
  <SettingsToggle
    class="settings-toggle--select"
    :label="t('settings.carModel.title')"
    :desc="t('settings.carModel.desc')"
  >
    <template #control>
      <div class="car-models" role="group" :aria-label="t('settings.carModel.title')">
        <button
          v-for="id in CAR_MODEL_IDS"
          :key="id"
          type="button"
          class="car-model"
          :class="{ 'car-model--active': settings.carModel === id }"
          :aria-pressed="settings.carModel === id"
          @click="settings.carModel = id"
        >
          <CarDrawing :model="id" class="car-preview" aria-hidden="true" />
          {{ t(`settings.carModel.${id}`) }}
        </button>
      </div>
    </template>
  </SettingsToggle>
</template>
