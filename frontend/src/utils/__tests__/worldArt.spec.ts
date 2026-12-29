import { describe, expect, it } from 'vitest'
import type { WorldStamp } from '@/services/worldApi'
import {
  BADGE_PICTURES,
  badgeOf,
  fitLetters,
  inkOf,
  insideOutline,
  memoryOf,
  shapePath,
  stampLetters,
  wornSpots,
  seedOf,
} from '../worldArt'

const box = { x: 0, y: 0, width: 100, height: 100 }

describe('worldArt', () => {
  it('gives the first steps a picture each and every later one the last', () => {
    const areas = [500, 1000, 2500, 10_000].map((value) => badgeOf({ kind: 'areas', value }))
    expect(areas).toEqual(['areas1', 'areas2', 'areas3', 'areas3'])
    const distances = [1000, 5000, 10_000, 100_000].map((value) =>
      badgeOf({ kind: 'distance', value }),
    )
    expect(distances).toEqual(['distance1', 'distance2', 'distance3', 'distance3'])
    expect(badgeOf({ kind: 'coast', value: null })).toBe('coast')
    expect(Object.values(BADGE_PICTURES).every(Boolean)).toBe(true)
  })

  it('goes round the inks when the car has been in more regions than there are', () => {
    expect([0, 5, 6].map(inkOf)).toEqual(['ink-1', 'ink-6', 'ink-1'])
  })

  it('draws north up and keeps a shape in proportion', () => {
    // One degree each way at the equator: a square in the box.
    const square = [
      [0, 0],
      [1, 0],
      [1, 1],
    ] as const
    expect(shapePath([square], box, true)).toBe('M0.0 100.0L0.0 0.0L100.0 0.0Z')
    // Twice as wide as high: centred, with room above and below.
    expect(
      shapePath(
        [
          [
            [0, 0],
            [1, 2],
          ],
        ],
        box,
      ),
    ).toBe('M0.0 75.0L100.0 25.0')
    expect(shapePath([], box)).toBe('')
    // A trip that never left the spot is a point, not a division by zero.
    expect(shapePath([[[5, 5]]], box)).not.toContain('NaN')
  })

  it('knows inside from outside, a hole included', () => {
    const ring = (a: number, b: number) =>
      [
        [a, a],
        [b, a],
        [b, b],
        [a, b],
      ] as [number, number][]
    const rings = [ring(0, 10), ring(4, 6)]
    expect(insideOutline([2, 2], rings)).toBe(true)
    expect(insideOutline([5, 5], rings)).toBe(false)
    expect(insideOutline([11, 5], rings)).toBe(false)
  })

  it('leaves joined scripts unspaced and sizes a long name down', () => {
    expect(stampLetters('São Paulo')).toEqual({ text: 'SÃO PAULO', spaced: true })
    expect(stampLetters('Diyarbakır', 'TR').text).toBe('DİYARBAKIR')
    expect(stampLetters('القاهرة').spaced).toBe(false)
    expect(stampLetters('กรุงเทพมหานคร').spaced).toBe(false)
    expect(fitLetters('Bath', 200, 22)).toBe(22)
    expect(fitLetters('Llanfairpwllgwyngyll', 200, 22)).toBeLessThan(14)
    expect(fitLetters('', 200, 22)).toBe(22)
  })

  it('wears the same stamp the same way every time', () => {
    expect(wornSpots(seedOf('NLDelft'), 3)).toEqual(wornSpots(seedOf('NLDelft'), 3))
    expect(wornSpots(seedOf('NLDelft'), 3)).not.toEqual(wornSpots(seedOf('NLBreda'), 3))
  })

  describe('memoryOf', () => {
    const now = new Date(2027, 11, 12, 10)
    const stamp = (tripId: number, startedAt: Date) =>
      ({ tripId, startedAt: startedAt.toISOString() }) as WorldStamp

    it('looks back on the same days of an earlier year first, the oldest one', () => {
      const stamps = [
        stamp(1, new Date(2027, 10, 12)),
        stamp(2, new Date(2026, 11, 13)),
        stamp(3, new Date(2025, 11, 11)),
      ]
      expect(memoryOf(stamps, now)).toEqual({ stamp: stamps[2], years: 2 })
      expect(memoryOf(stamps.slice(0, 2), now)?.years).toBe(1)
      expect(memoryOf(stamps.slice(0, 1), now)).toEqual({ stamp: stamps[0], years: 0 })
    })

    it('has nothing to say in between', () => {
      expect(
        memoryOf([stamp(1, new Date(2027, 11, 5)), stamp(2, new Date(2026, 5, 1))], now),
      ).toBeNull()
    })
  })
})
