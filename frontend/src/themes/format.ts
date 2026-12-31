import type { Theme } from '@/stores/settingsShared'

/**
 * The tokens of main.css a theme may set, each a plain colour. The style guide says what each one
 * colours. Everything else (sizes, shadows, the map places' colours) stays the app's own, so a
 * theme cannot break the layout, and a token can be renamed as long as it is not in this list.
 */
export const THEME_TOKENS = [
  '--color-bg',
  '--color-surface',
  '--color-surface-2',
  '--color-border',
  '--color-text',
  '--color-text-muted',
  '--color-primary',
  '--color-primary-light',
  '--color-primary-fill',
  '--color-on-primary',
  '--color-success',
  '--color-success-text',
  '--color-on-success',
  '--color-warning',
  '--color-warning-text',
  '--color-danger',
  '--color-danger-text',
  '--color-danger-fill',
  '--color-danger-badge',
  '--color-info',
  '--color-info-text',
  '--brand-mark',
  '--brand-route',
  '--series-1',
  '--series-2',
  '--series-3',
  '--series-4',
  '--series-5',
  '--series-6',
  '--chart-text',
  '--chart-grid',
  '--chart-bar',
  '--chart-charge',
  '--chart-elevation',
  '--chart-12v',
  '--route-line',
  '--route-outline',
  '--route-phone',
  '--route-start',
  '--route-end',
] as const

/** The moving backgrounds the app has, which a theme can ask for by name (themes/effects.ts). */
export const THEME_EFFECTS = ['fireworks'] as const

export type ThemeEffect = (typeof THEME_EFFECTS)[number]

export type ThemeToken = (typeof THEME_TOKENS)[number]

/** A colour theme, as its JSON file has it. */
export interface ThemeDefinition {
  id: string
  /** As the settings show it; a name is not translated. */
  name: string
  author: string
  /** The built-in theme it starts from: what it leaves out, and how the maps are drawn. */
  base: Theme
  /** The moving background it comes with, if any. */
  effect?: ThemeEffect
  tokens: Partial<Record<ThemeToken, string>>
}

/** What came of reading a theme file: the theme, unless it is no theme at all, and what is wrong with it. */
export interface ParsedTheme {
  theme: ThemeDefinition | null
  problems: string[]
}

/** What a theme may be called in the settings: lower-case letters, digits and dashes. */
export const THEME_ID = /^[a-z0-9][a-z0-9-]{0,39}$/

/** The choices that are no theme file, whose names no file can take. */
export const BUILT_IN_CHOICES: readonly string[] = ['dark', 'light', 'system']

const HEX_COLOR = /^#(?:[\da-f]{3}|[\da-f]{6})$/i
const MAX_NAME_LENGTH = 40

const isToken = (name: string): name is ThemeToken =>
  (THEME_TOKENS as readonly string[]).includes(name)

const isEffect = (name: unknown): name is ThemeEffect =>
  (THEME_EFFECTS as readonly unknown[]).includes(name)

const text = (value: unknown): string =>
  typeof value === 'string' ? value.trim().slice(0, MAX_NAME_LENGTH) : ''

/**
 * Reads a theme file. Without an id, a name and a base there is no theme; an effect or a token
 * that is unknown, or no colour, is left out, and the rest of the theme still works, so a theme written for another
 * version does not disappear. The problems are for whoever wrote the file, in English.
 */
export function parseTheme(raw: unknown): ParsedTheme {
  if (typeof raw !== 'object' || raw === null || Array.isArray(raw))
    return { theme: null, problems: ['it is not a JSON object'] }

  const { id, name, author, base, effect, tokens } = raw as Record<string, unknown>
  const problems: string[] = []
  if (typeof id !== 'string' || !THEME_ID.test(id))
    problems.push('"id" must be lower-case letters, digits and dashes, 40 at most')
  else if (BUILT_IN_CHOICES.includes(id)) problems.push(`"id" cannot be "${id}"`)
  if (!text(name)) problems.push('"name" is missing')
  if (base !== 'dark' && base !== 'light') problems.push('"base" must be "dark" or "light"')
  if (typeof tokens !== 'object' || tokens === null || Array.isArray(tokens))
    problems.push('"tokens" must be an object')
  if (problems.length > 0) return { theme: null, problems }

  const accepted: ThemeDefinition['tokens'] = {}
  for (const [token, value] of Object.entries(tokens as Record<string, unknown>)) {
    if (!isToken(token)) problems.push(`"${token}" is not a token a theme can set`)
    else if (typeof value !== 'string' || !HEX_COLOR.test(value))
      problems.push(`"${token}" must be a colour such as #4fb3a5`)
    else accepted[token] = value
  }
  if (effect !== undefined && !isEffect(effect))
    problems.push(`"effect" must be one of: ${THEME_EFFECTS.join(', ')}`)
  return {
    theme: {
      id: id as string,
      name: text(name),
      author: text(author),
      base: base as Theme,
      ...(isEffect(effect) && { effect }),
      tokens: accepted,
    },
    problems,
  }
}
