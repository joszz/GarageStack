import { describe, it, expect } from 'vitest'
import {
  CHARGE_RING,
  GAUGE_DIAL,
  dialArcLength,
  dialArcPath,
  dialBearing,
  dialDashOffset,
  dialPoint,
} from '../carDiagram/gaugeDial'

describe('gaugeDial', () => {
  it('runs the arc from -135 through the top to +135', () => {
    expect(dialBearing(0)).toBe(-135)
    expect(dialBearing(0.5)).toBe(0)
    expect(dialBearing(1)).toBe(135)
  })

  it('holds a share outside 0 to 1 at the ends of the arc', () => {
    const length = dialArcLength(GAUGE_DIAL)
    expect(dialBearing(-0.2)).toBe(-135)
    expect(dialBearing(1.4)).toBe(135)
    expect(dialDashOffset(GAUGE_DIAL, 2)).toBe(0)
    expect(dialDashOffset(GAUGE_DIAL, -1)).toBe(length)
  })

  it('fills the arc by the share given', () => {
    const length = dialArcLength(CHARGE_RING)
    expect(dialDashOffset(CHARGE_RING, 0)).toBe(length)
    expect(dialDashOffset(CHARGE_RING, 0.25)).toBeCloseTo(length * 0.75)
  })

  it('measures three quarters of the circle', () => {
    expect(dialArcLength({ cx: 0, cy: 0, r: 10 })).toBeCloseTo(15 * Math.PI)
  })

  it('finds the top of the dial straight above its centre', () => {
    const top = dialPoint(GAUGE_DIAL, 0)
    expect(top.x).toBeCloseTo(GAUGE_DIAL.cx)
    expect(top.y).toBeCloseTo(GAUGE_DIAL.cy - GAUGE_DIAL.r)
  })

  it('finds a point at the radius given', () => {
    const right = dialPoint(GAUGE_DIAL, 90, 10)
    expect(right.x).toBeCloseTo(GAUGE_DIAL.cx + 10)
    expect(right.y).toBeCloseTo(GAUGE_DIAL.cy)
  })

  it('draws the arc from its empty end to its full end the long way round', () => {
    const dial = { cx: 0, cy: 0, r: 10 }
    const from = dialPoint(dial, -135)
    const to = dialPoint(dial, 135)
    expect(dialArcPath(dial)).toBe(`M ${from.x} ${from.y} A 10 10 0 1 1 ${to.x} ${to.y}`)
  })

  it('fills the box of the charge ring with the ring, its stroke included', () => {
    // The box is 200 by 200 and the stroke 3.6 wide.
    expect(CHARGE_RING.cx - CHARGE_RING.r - 1.8).toBeCloseTo(0)
    expect(CHARGE_RING.cy + CHARGE_RING.r + 1.8).toBeCloseTo(200)
  })
})
