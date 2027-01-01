<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { haptic, HAPTIC_LEVELS, type HapticLevel } from '@/utils/haptics'
import SettingsSelect from '../SettingsSelect.vue'

const { t } = useI18n()
const settings = useUiSettingsStore()

// Picking a level plays it, as no word says how it feels on this phone.
const level = computed({
  get: () => settings.hapticLevel,
  set: (next: HapticLevel) => {
    settings.hapticLevel = next
    haptic('firm')
  },
})

const options = computed(() =>
  HAPTIC_LEVELS.map((value) => ({ value, label: t(`settings.haptics.levels.${value}`) })),
)
</script>

<template>
  <SettingsSelect
    id="footer-select-haptics"
    v-model="level"
    :label="t('settings.haptics.label')"
    :desc="t('settings.haptics.desc')"
    :options="options"
  />
</template>
