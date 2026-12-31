import { defineStore } from 'pinia'
import { computed, ref } from 'vue'
import { fetchAddedThemes } from '@/services/themesApi'
import { BUNDLED_THEMES } from '@/themes/bundled'
import type { ThemeDefinition } from '@/themes/format'
import { appliedTheme } from '@/utils/theme'

/** The colour themes there are to choose from, beside light, dark and the device's own preference. */
export const useThemesStore = defineStore('themes', () => {
  const isBundled = (id: string) => BUNDLED_THEMES.some((theme) => theme.id === id)

  // The themes this installation adds. Until they are asked for, the one this browser showed last,
  // so the page keeps its colours while they load and without a connection.
  const last = appliedTheme()
  const added = ref<ThemeDefinition[]>(last ? [last] : [])
  const themes = computed<readonly ThemeDefinition[]>(() => [
    ...BUNDLED_THEMES,
    ...added.value.filter((theme) => !isBundled(theme.id)),
  ])

  let loading: Promise<void> | null = null

  /** Asks for the installation's own themes, once per visit. */
  function load(): Promise<void> {
    loading ??= fetchAddedThemes().then(
      (found) => void (added.value = found),
      // No connection: what is known stays, and the next one to ask tries again.
      () => void (loading = null),
    )
    return loading
  }

  /** The theme with this id, or null: one of the built-in choices, or a theme that is gone. */
  function find(id: string): ThemeDefinition | null {
    return themes.value.find((theme) => theme.id === id) ?? null
  }

  return { themes, find, isBundled, load }
})
