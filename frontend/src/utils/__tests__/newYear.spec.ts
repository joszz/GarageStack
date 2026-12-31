import { describe, expect, it } from 'vitest'
import { formatCountdown, newYearAt } from '../newYear'

describe('newYearAt', () => {
  it.each([
    ['in summer', new Date(2026, 6, 1), { phase: 'none' }],
    ['on 1 December', new Date(2026, 11, 1, 9), { phase: 'days', year: 2027, days: 31 }],
    [
      'on the evening of the 30th',
      new Date(2026, 11, 30, 23),
      { phase: 'days', year: 2027, days: 2 },
    ],
    ['on the last day', new Date(2026, 11, 31), { phase: 'countdown', year: 2027, seconds: 86400 }],
    [
      'in the last half second',
      new Date(2026, 11, 31, 23, 59, 59, 500),
      { phase: 'countdown', year: 2027, seconds: 1 },
    ],
    ['at midnight', new Date(2027, 0, 1), { phase: 'happy', year: 2027, fresh: true }],
    ['the next morning', new Date(2027, 0, 1, 9), { phase: 'happy', year: 2027, fresh: false }],
    ['on 1 February', new Date(2027, 1, 1), { phase: 'none' }],
  ])('%s', (_, now, expected) => {
    expect(newYearAt(now)).toEqual(expected)
  })
})

it.each([
  [5, '0:00:05'],
  [5025, '1:23:45'],
  [86400, '24:00:00'],
])('formatCountdown writes %i seconds as %s', (seconds, text) => {
  expect(formatCountdown(seconds)).toBe(text)
})
