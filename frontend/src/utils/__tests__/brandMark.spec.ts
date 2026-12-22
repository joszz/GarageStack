import { describe, it, expect } from 'vitest'
import { MARK_CENTRING, MARK_DOTS, MARK_G_PATHS, MARK_INK, markSvgBody } from '../brandMark'

describe('brandMark', () => {
  it('paints the G and the S route in their own colours, dots in the route colour', () => {
    const body = markSvgBody('#111111', '#222222')

    expect(body.match(/stroke="#111111"/g)).toHaveLength(MARK_G_PATHS.length)
    expect(body.match(/stroke="#222222"/g)).toHaveLength(1)
    expect(body.match(/<circle [^>]*fill="#222222"/g)).toHaveLength(MARK_DOTS.length)
  })

  it('puts the route dots on the ends of the S, inside the ink box', () => {
    for (const [cx, cy] of MARK_DOTS) {
      expect(cx).toBeGreaterThan(MARK_INK.x)
      expect(cx).toBeLessThan(MARK_INK.x + MARK_INK.width)
      expect(cy).toBeGreaterThan(MARK_INK.y)
      expect(cy).toBeLessThan(MARK_INK.y + MARK_INK.height)
    }
  })

  it('centres the ink in the 64-unit box', () => {
    expect(MARK_CENTRING).toBe('translate(-1.6 0)')
  })
})
