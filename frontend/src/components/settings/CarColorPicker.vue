<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import {
  CAR_COLOR_SCHEMES,
  CUSTOM_CAR_COLOR_SCHEME,
  useUiSettingsStore,
  type CarColors,
} from '@/stores/settingsUi'
import { CAR_SILHOUETTE_MARKUP, CAR_SILHOUETTE_VIEWBOX } from '@/assets/carSilhouette'
import SettingsToggle from '../SettingsToggle.vue'
import ColorSwatches, { type SwatchChoice } from '../ColorSwatches.vue'

const { t } = useI18n()
const settings = useUiSettingsStore()

const customActive = computed(() => settings.carColorScheme === CUSTOM_CAR_COLOR_SCHEME)

// The presets, then the user's own pair, shown as a rainbow until there is one.
const choices = computed((): SwatchChoice[] => [
  ...CAR_COLOR_SCHEMES.map((scheme) => ({
    id: scheme.id,
    label: t(`settings.carColor.${scheme.id}`),
    paint: scheme,
  })),
  {
    id: CUSTOM_CAR_COLOR_SCHEME,
    label: t('settings.carColor.custom'),
    paint: settings.carCustomColors,
    icon: 'palette',
  },
])

const customFields: { key: keyof CarColors; label: string }[] = [
  { key: 'primary', label: 'settings.carColor.primary' },
  { key: 'secondary', label: 'settings.carColor.secondary' },
]

// Written on every move of the picker, so the car on the page follows it; the save waits for the
// burst to end. The pickers only show while custom is chosen, so the paints on screen are the
// custom pair.
function setCustomColor(key: keyof CarColors, event: Event) {
  const value = (event.target as HTMLInputElement).value
  settings.carCustomColors = { ...settings.carColors, [key]: value }
}
</script>

<template>
  <SettingsToggle
    class="settings-toggle--select"
    :label="t('settings.carColor.title')"
    :desc="t('settings.carColor.desc')"
  >
    <template #control>
      <div class="car-color-picker">
        <ColorSwatches
          :choices="choices"
          :chosen="settings.carColorScheme"
          :label="t('settings.carColor.title')"
          @choose="settings.chooseCarColorScheme"
        />
        <div v-if="customActive" class="car-color-custom">
          <!-- The dialog hides the dashboard's car, so the picked paints show on this one. -->
          <svg
            class="car-color-preview"
            :viewBox="CAR_SILHOUETTE_VIEWBOX"
            aria-hidden="true"
            v-html="CAR_SILHOUETTE_MARKUP"
          />
          <div class="car-color-custom__fields">
            <label v-for="field in customFields" :key="field.key" class="car-color-custom__field">
              <input
                type="color"
                class="car-color-input"
                :value="settings.carColors[field.key]"
                @input="setCustomColor(field.key, $event)"
              />
              {{ t(field.label) }}
            </label>
          </div>
        </div>
      </div>
    </template>
  </SettingsToggle>
</template>
