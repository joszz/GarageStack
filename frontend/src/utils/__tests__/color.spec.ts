import { describe, expect, it } from 'vitest'
import { contrastOn, luminance, parseColor, withAlpha } from '@/utils/color'

const rgba = (value: string) => parseColor(value)!

describe('parseColor', () => {
  it.each([
    ['#fff', { r: 255, g: 255, b: 255, a: 1 }],
    ['#3B82F6', { r: 59, g: 130, b: 246, a: 1 }],
    ['rgb(16 185 129 / 0.5)', { r: 16, g: 185, b: 129, a: 0.5 }],
    ['hsl(0, 100%, 50%)', { r: 255, g: 0, b: 0, a: 1 }],
  ])('reads %s', (value, expected) => {
    expect(parseColor(value)).toEqual(expected)
  })

  it.each(['red', 'var(--color-bg)', '#ff', 'rgb(1, 2)'])(
    'does not take %s for a colour',
    (value) => {
      expect(parseColor(value)).toBeNull()
    },
  )
})

it('measures contrast as WCAG does, through a translucent colour', () => {
  expect(contrastOn(rgba('#000'), rgba('#fff'))).toBeCloseTo(21)
  expect(contrastOn(rgba('#767676'), rgba('#fff'))).toBeCloseTo(4.54, 1)
  expect(contrastOn(rgba('rgb(0 0 0 / 0)'), rgba('#fff'))).toBeCloseTo(1)
  expect(luminance(rgba('#fff'))).toBeCloseTo(1)
})

it('puts a colour at an opacity, and leaves what is no colour alone', () => {
  expect(withAlpha('#22c55e', 0.12)).toBe('rgba(34,197,94,0.12)')
  expect(withAlpha('transparent', 0.5)).toBe('transparent')
})
