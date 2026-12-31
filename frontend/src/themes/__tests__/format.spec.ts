import { describe, expect, it } from 'vitest'
import { parseTheme } from '@/themes/format'

const file = {
  id: 'sepia',
  name: 'Sepia',
  author: 'Someone',
  base: 'light',
  tokens: { '--color-bg': '#f4ecd8' },
}

describe('parseTheme', () => {
  it('reads a theme', () => {
    expect(parseTheme(file)).toEqual({ theme: file, problems: [] })
  })

  it.each([
    ['no object', 'sepia', 'not a JSON object'],
    ['an id with a slash', { ...file, id: '../sepia' }, '"id"'],
    ['the id of a built-in choice', { ...file, id: 'dark' }, '"id" cannot be "dark"'],
    ['no name', { ...file, name: ' ' }, '"name"'],
    ['another base', { ...file, base: 'dim' }, '"base"'],
    ['no tokens', { ...file, tokens: undefined }, '"tokens"'],
  ])('refuses %s, and says why', (_, raw, problem) => {
    const { theme, problems } = parseTheme(raw)

    expect(theme).toBeNull()
    expect(problems.join()).toContain(problem)
  })

  it('reads the effect it comes with, and leaves out one this version does not have', () => {
    expect(parseTheme({ ...file, effect: 'fireworks' }).theme!.effect).toBe('fireworks')

    const { theme, problems } = parseTheme({ ...file, effect: 'snow' })
    expect(theme).toEqual(file)
    expect(problems.join()).toContain('"effect"')
  })

  // A token renamed in a later version, or a typing mistake, should not take the theme away.
  it('leaves out what a theme cannot set, and keeps the rest', () => {
    const { theme, problems } = parseTheme({
      ...file,
      tokens: {
        '--color-bg': '#f4ecd8',
        '--sidebar-width': '#000000',
        '--color-text': 'url(https://example.invalid/x)',
        '--color-primary': 'red; background: blue',
      },
    })

    expect(theme!.tokens).toEqual({ '--color-bg': '#f4ecd8' })
    expect(problems).toHaveLength(3)
  })
})
