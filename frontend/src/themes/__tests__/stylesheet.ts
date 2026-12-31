import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import type { Theme } from '@/stores/settingsShared'
import type { ThemeDefinition } from '@/themes/format'

// main.css as it is on disk: the tests check a theme against the tokens it builds on.
const css = readFileSync(resolve(process.cwd(), 'src/assets/main.css'), 'utf8').replace(
  /\/\*[\s\S]*?\*\//g,
  '',
)

function tokensOf(selector: string): Record<string, string> {
  const start = css.indexOf(`${selector} {`)
  const block = css.slice(start, css.indexOf('\n}', start))
  return Object.fromEntries(
    [...block.matchAll(/(--[\w-]+):\s*([^;]+);/g)].map((match) => [match[1]!, match[2]!.trim()]),
  )
}

const dark = tokensOf('[data-theme]')
const light = tokensOf("\n[data-theme='light']")

/** What a token comes to in a theme: its own value, else its base's, with var() followed. */
export function tokenIn(theme: Pick<ThemeDefinition, 'base' | 'tokens'>, name: string): string {
  const tokens: Record<string, string> = {
    ...dark,
    ...(theme.base === 'light' ? light : {}),
    ...theme.tokens,
  }
  let value = tokens[name] ?? ''
  for (let reference; (reference = /^var\((--[\w-]+)\)$/.exec(value));)
    value = tokens[reference[1]!] ?? ''
  return value
}

export const BASES: { id: Theme; base: Theme; tokens: ThemeDefinition['tokens'] }[] = [
  { id: 'dark', base: 'dark', tokens: {} },
  { id: 'light', base: 'light', tokens: {} },
]
