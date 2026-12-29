import { describe, it, expect } from 'vitest'
import { markWords, searchParts, searchWords, snippet } from '../../../site/assets/search-match.js'

const part = (guide, title, text = '') => ({ href: `${title}.html`, guide, title, text })
const titles = (parts, query) => searchParts(parts, query).map(({ title }) => title)

describe('searchParts', () => {
  const parts = [
    part('Map', 'Map', 'Every trip on one map.'),
    part('Map', 'Speed limits', 'Green within the limit, red above it.'),
    part('Configuration', 'Database', 'POSTGRES_HOST is the database server.'),
    part('Architecture', 'Trips', 'The Worker checks the speed of a trip and its limits.'),
  ]

  it('finds only what holds every word, whatever the case', () => {
    expect(titles(parts, 'SPEED red')).toEqual(['Speed limits'])
    expect(titles(parts, 'postgres_host')).toEqual(['Database'])
    expect(titles(parts, 'speed kangaroo')).toEqual([])
  })

  it('puts a word in the heading before one in the text', () => {
    expect(titles([...parts].reverse(), 'speed limits')).toEqual(['Speed limits', 'Trips'])
  })

  it('takes a word from the name of the guide too', () => {
    expect(titles(parts, 'configuration server')).toEqual(['Database'])
  })

  it('puts the start of a word before the middle of one', () => {
    const cars = [part('A', 'Unlocked'), part('B', 'Locked')]
    expect(titles(cars, 'lock')).toEqual(['Locked', 'Unlocked'])
  })

  it('puts the words together before the words apart', () => {
    const cars = [part('A', 'One', 'home of the assistant'), part('B', 'Two', 'the home assistant')]
    expect(titles(cars, 'home assistant')).toEqual(['Two', 'One'])
  })

  it('keeps the order of the menu for equal ones, and stops at ten', () => {
    const many = Array.from({ length: 15 }, (_, index) => part('Guide', `Part ${index}`, 'same'))
    expect(titles(many, 'same')).toEqual(many.slice(0, 10).map(({ title }) => title))
  })

  it('does not put a guide first for repeating the words of its heading', () => {
    const same = [
      part('Planner', 'Climate schedules', 'Warm when you leave.'),
      part('Architecture', 'Climate schedules', 'It runs climate schedules itself.'),
    ]
    expect(searchParts(same, 'climate schedule').map(({ guide }) => guide)).toEqual([
      'Planner',
      'Architecture',
    ])
  })

  it('finds nothing for an empty search', () => {
    expect(searchParts(parts, '  ')).toEqual([])
  })
})

describe('snippet', () => {
  const words = 'word '.repeat(40)

  it('shows a short text whole', () => {
    expect(snippet('Every trip on one map.', ['map'])).toBe('Every trip on one map.')
  })

  it('cuts a long text around the first word found, between words', () => {
    const cut = snippet(`${words}needle ${words}`.trim(), ['needle'])
    expect(cut).toMatch(/^… (word )+needle (word )+…$/)
    expect(cut.length).toBeLessThan(140)
  })

  it('starts at the beginning when the word was found elsewhere', () => {
    expect(snippet(words, ['needle'])).toMatch(/^word .* …$/)
  })

  it('shows the word in a text without spaces', () => {
    const long = `${'x'.repeat(200)}needle${'y'.repeat(300)}`
    expect(snippet(long, ['needle'])).toContain('needle')
  })
})

describe('markWords', () => {
  it('marks the words and keeps the text as it is', () => {
    const pieces = markWords('Charging and charge (AC)', searchWords('charge charging (ac)'))
    expect(pieces.filter(({ marked }) => marked).map(({ text }) => text)).toEqual([
      'Charging',
      'charge',
      '(AC)',
    ])
    expect(pieces.map(({ text }) => text).join('')).toBe('Charging and charge (AC)')
  })

  it('marks nothing without words', () => {
    expect(markWords('text', [])).toEqual([{ text: 'text', marked: false }])
  })
})
