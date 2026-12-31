import type { Theme } from '@/stores/settingsShared'
import { parseTheme, THEME_TOKENS, type ThemeDefinition } from '@/themes/format'

/**
 * The browser chrome's colour per theme: the page background (--color-bg in main.css), so the
 * address bar and an installed app's title bar run on from the page.
 */
export const THEME_COLORS: Record<Theme, string> = {
  dark: '#0f1117',
  light: '#f0f4f8',
}

/** Where the chosen colour theme is kept for public/theme-init.js, which runs before the app. */
export const APPLIED_THEME_KEY = 'garagestack-theme'

/** The colour theme this browser showed last, or null. */
export function appliedTheme(): ThemeDefinition | null {
  try {
    return parseTheme(JSON.parse(localStorage.getItem(APPLIED_THEME_KEY) ?? 'null')).theme
  } catch {
    return null
  }
}

/** Sets a colour theme's tokens on an element, and clears those it leaves to its base. */
export function setThemeTokens(element: HTMLElement, tokens: ThemeDefinition['tokens']): void {
  for (const token of THEME_TOKENS) {
    const value = tokens[token]
    if (value) element.style.setProperty(token, value)
    else element.style.removeProperty(token)
  }
}

/**
 * Puts a theme on the document: `data-theme` (dark or light), which the stylesheet's tokens
 * follow, a colour theme's own tokens over those, and the theme-color meta tags. index.html ships
 * one tag per OS preference; once a theme is chosen, both name the chosen one, so a light page on
 * a dark phone no longer gets a dark address bar. public/theme-init.js does the same before the
 * app loads, from the copy kept here; keep the two in step.
 */
export function applyTheme(
  base: Theme,
  custom: ThemeDefinition | null = null,
  doc: Document = document,
): void {
  doc.documentElement.dataset.theme = base
  setThemeTokens(doc.documentElement, custom?.tokens ?? {})
  if (custom?.effect) doc.documentElement.dataset.themeEffect = custom.effect
  else delete doc.documentElement.dataset.themeEffect
  for (const meta of doc.querySelectorAll<HTMLMetaElement>('meta[name="theme-color"]')) {
    meta.removeAttribute('media')
    meta.content = custom?.tokens['--color-bg'] ?? THEME_COLORS[base]
  }
  try {
    if (custom) localStorage.setItem(APPLIED_THEME_KEY, JSON.stringify(custom))
    else localStorage.removeItem(APPLIED_THEME_KEY)
  } catch {
    // Storage blocked: the next visit starts in the base theme until the app runs.
  }
}

/** What a colour token stands for on the page now, or `fallback` where the stylesheet is not. */
export function readToken(name: string, fallback: string, doc: Document = document): string {
  return getComputedStyle(doc.documentElement).getPropertyValue(name).trim() || fallback
}
