import { describe, it, expect } from 'vitest'
import {
  DIAL_ARC_LENGTH,
  DIAL_CX,
  DIAL_CY,
  DIAL_R,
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
    expect(dialBearing(-0.2)).toBe(-135)
    expect(dialBearing(1.4)).toBe(135)
    expect(dialDashOffset(2)).toBe(0)
    expect(dialDashOffset(-1)).toBe(DIAL_ARC_LENGTH)
  })

  it('fills the arc by the share given', () => {
    expect(dialDashOffset(0)).toBe(DIAL_ARC_LENGTH)
    expect(dialDashOffset(0.25)).toBeCloseTo(DIAL_ARC_LENGTH * 0.75)
  })

  it('finds the top of the dial straight above its centre', () => {
    const top = dialPoint(0)
    expect(top.x).toBeCloseTo(DIAL_CX)
    expect(top.y).toBeCloseTo(DIAL_CY - DIAL_R)
  })

  it('finds a point at the radius given', () => {
    const right = dialPoint(90, 10)
    expect(right.x).toBeCloseTo(DIAL_CX + 10)
    expect(right.y).toBeCloseTo(DIAL_CY)
  })
})
