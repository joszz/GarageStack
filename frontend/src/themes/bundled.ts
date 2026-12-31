import { parseTheme, type ThemeDefinition } from './format'

/** Every JSON file in this folder, by its path: a theme added there is in the settings. */
export const bundledFiles = import.meta.glob<unknown>('./*.json', {
  eager: true,
  import: 'default',
})

/** The themes that ship with the app, in the order of their file names. */
export const BUNDLED_THEMES: readonly ThemeDefinition[] = Object.values(bundledFiles).flatMap(
  (file) => parseTheme(file).theme ?? [],
)
