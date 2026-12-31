import { defineStore } from 'pinia'
import { computed } from 'vue'
import { BUNDLED_THEMES } from '@/themes/bundled'
import type { ThemeDefinition } from '@/themes/format'

/** The colour themes there are to choose from, beside light, dark and the device's own preference. */
export const useThemesStore = defineStore('themes', () => {
  const themes = computed<readonly ThemeDefinition[]>(() => BUNDLED_THEMES)

  /** The theme with this id, or null: one of the built-in choices, or a theme that is gone. */
  function find(id: string): ThemeDefinition | null {
    return themes.value.find((theme) => theme.id === id) ?? null
  }

  return { themes, find }
})
