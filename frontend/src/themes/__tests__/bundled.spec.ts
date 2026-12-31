import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { describe, expect, it } from 'vitest'
import { BUNDLED_THEMES, bundledFiles } from '@/themes/bundled'
import { parseTheme, THEME_TOKENS } from '@/themes/format'
import { contrastOn, parseColor } from '@/utils/color'
import { BASES, tokenIn } from './stylesheet'

// Text and what it lies on, wherever the app puts the two together: 4.5:1, the style guide's rule.
const SURFACES = ['--color-bg', '--color-surface', '--color-surface-2']
const TEXT_ON: [text: string, on: string][] = [
  ...SURFACES.flatMap((on): [string, string][] => [
    ['--color-text', on],
    ['--color-text-muted', on],
  ]),
  ['--color-primary-light', '--color-surface'],
  ['--color-success-text', '--color-surface'],
  ['--color-warning-text', '--color-surface'],
  ['--color-danger-text', '--color-surface'],
  ['--color-info-text', '--color-surface'],
  ['--chart-text', '--color-surface'],
  ['--color-on-primary', '--color-primary-fill'],
  ['--color-on-success', '--color-success-text'],
  ['#ffffff', '--color-danger-fill'],
  ['#ffffff', '--color-danger-badge'],
]

function contrast(theme: Parameters<typeof tokenIn>[0], text: string, on: string): number {
  const color = (name: string) => parseColor(name.startsWith('#') ? name : tokenIn(theme, name))!
  return contrastOn(color(text), color(on))
}

describe('the bundled themes', () => {
  it.each(Object.entries(bundledFiles))('%s is a valid theme', (path, file) => {
    const { theme, problems } = parseTheme(file)

    expect(problems).toEqual([])
    expect(`./${theme!.id}.json`).toBe(path)
  })

  it('each has an id of its own', () => {
    const ids = BUNDLED_THEMES.map((theme) => theme.id)
    expect(new Set(ids).size).toBe(ids.length)
  })

  it.each([...BASES, ...BUNDLED_THEMES])('$id keeps every text readable', (theme) => {
    const tooFaint = TEXT_ON.map(([text, on]) => ({
      pair: `${text} on ${on}`,
      ratio: Math.round(contrast(theme, text, on) * 100) / 100,
    })).filter(({ ratio }) => ratio < 4.5)

    expect(tooFaint).toEqual([])
  })

  // A line in a chart or on a card is no text: 3:1 is what WCAG asks of it.
  it.each(BUNDLED_THEMES)('$id keeps every line it colours visible on a card', (theme) => {
    const lines = Object.keys(theme.tokens).filter(
      (token) => /^--(series|chart)-/.test(token) && token !== '--chart-grid',
    )

    expect(lines.filter((line) => contrast(theme, line, '--color-surface') < 3)).toEqual([])
  })
})

describe('the tokens a theme may set', () => {
  it.each(THEME_TOKENS)('%s is a token of main.css, and in the style guide', (token) => {
    const guide = readFileSync(resolve(process.cwd(), '../documentation/STYLE_GUIDE.md'), 'utf8')

    expect(tokenIn(BASES[0]!, token)).toMatch(/^#/)
    expect(guide).toContain(`\`${token}\``)
  })
})
