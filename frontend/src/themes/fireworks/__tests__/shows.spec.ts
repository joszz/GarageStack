import { describe, expect, it } from 'vitest'
import { dotsOf } from '../digits'
import { ambient, countdown, midnight, onRequest, OPENING } from '../shows'
import { LIT_WINDOWS, SKYLINE_HEIGHT, SKYLINE_PATH, SKYLINE_WIDTH, STARRY_SKY } from '../sky'

describe('the shows', () => {
  // WCAG 2.3.1: nothing flashes more than three times in a second.
  it.each([
    ['the opening', OPENING],
    ['one behind the page', ambient(() => 0.9)],
    ['one on request', onRequest(2027)],
    ['midnight', midnight(2027)],
  ])('%s never has more than three bursts in a second', (_, cues) => {
    const most = Math.max(
      ...cues.map(({ at }) => cues.filter((cue) => cue.at >= at && cue.at < at + 1).length),
    )
    expect(most).toBeLessThanOrEqual(3)
  })

  it('spells the year in season, and leaves it out otherwise', () => {
    expect(onRequest(2027).flatMap((cue) => cue.text ?? [])).toEqual(['2027'])
    expect(onRequest(null).some((cue) => cue.text)).toBe(false)
    expect(midnight(2027)[0]).toEqual({ at: 0, text: '2027' })
  })

  it('counts down a number a second', () => {
    expect(countdown(9)).toEqual([{ at: 0, text: '9', lasts: 1.05 }])
  })
})

describe('dotsOf', () => {
  it('puts the digits beside each other', () => {
    const one = dotsOf('1')
    const four = dotsOf('2027')

    expect(four.rows).toBe(one.rows)
    expect(four.columns).toBeGreaterThan(one.columns * 4)
    expect(Math.max(...four.dots.map(([column]) => column))).toBeLessThan(four.columns)
    expect(Math.max(...four.dots.map(([, row]) => row))).toBeLessThan(four.rows)
  })

  it('skips what is no digit', () => {
    expect(dotsOf('x').dots).toEqual([])
  })
})

describe('the sky', () => {
  it('fills the width with buildings, their lights inside them', () => {
    const edges = [...SKYLINE_PATH.matchAll(/H(\d+)/g)].map(([, x]) => Number(x))
    expect(Math.max(...edges)).toBe(SKYLINE_WIDTH)
    expect(LIT_WINDOWS.length).toBeGreaterThan(30)
    expect(LIT_WINDOWS.every(({ x, y }) => x < SKYLINE_WIDTH && y < SKYLINE_HEIGHT)).toBe(true)
  })

  it('has every star in a place of its own', () => {
    expect(new Set(STARRY_SKY.map(({ x, y }) => `${x},${y}`)).size).toBe(STARRY_SKY.length)
  })
})
