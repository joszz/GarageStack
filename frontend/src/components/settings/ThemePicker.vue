<script setup lang="ts">
import '@/assets/themePicker.css'
import { computed, onMounted } from 'vue'
import { useI18n } from 'vue-i18n'
import type { Theme } from '@/stores/settingsShared'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { useThemesStore } from '@/stores/themes'
import type { ThemeDefinition } from '@/themes/format'
import SettingsToggle from '../SettingsToggle.vue'
import ThemePreview from './ThemePreview.vue'

// Light, dark or the device's own, and the colour themes, each shown as a page in its colours.

const { t } = useI18n()
const settings = useUiSettingsStore()
const themes = useThemesStore()
onMounted(themes.load)

interface Choice {
  id: string
  name: string
  base: Theme
  tokens?: ThemeDefinition['tokens']
}

const choices = computed((): Choice[] => [
  { id: 'system', name: t('settings.theme.system'), base: 'light' },
  { id: 'light', name: t('settings.theme.light'), base: 'light' },
  { id: 'dark', name: t('settings.theme.dark'), base: 'dark' },
  ...themes.themes,
])
// Shown on or off as it is now; from then on this device keeps what was chosen.
const moves = computed({
  get: () => settings.themeMoves,
  set: (value) => (settings.themeEffects = value),
})
</script>

<template>
  <SettingsToggle
    class="settings-toggle--stacked"
    :label="t('settings.theme.label')"
    :desc="t('settings.theme.desc')"
  >
    <template #control>
      <div class="theme-picker" role="group" :aria-label="t('settings.theme.label')">
        <button
          v-for="choice in choices"
          :key="choice.id"
          type="button"
          class="theme-choice"
          :class="{ 'theme-choice--active': settings.theme === choice.id }"
          :aria-pressed="settings.theme === choice.id"
          @click="settings.theme = choice.id"
        >
          <span class="theme-choice__picture">
            <ThemePreview :base="choice.base" :tokens="choice.tokens" />
            <!-- Half of each: which one shows is up to the device. -->
            <ThemePreview
              v-if="choice.id === 'system'"
              class="theme-preview--other-half"
              base="dark"
            />
          </span>
          <span class="theme-choice__name">{{ choice.name }}</span>
        </button>
      </div>
    </template>
  </SettingsToggle>
  <SettingsToggle
    v-if="settings.colorTheme?.effect"
    v-model="moves"
    :label="t('settings.themeEffects.label')"
    :desc="t('settings.themeEffects.desc')"
    input-id="footer-toggle-theme-effects"
  />
</template>
