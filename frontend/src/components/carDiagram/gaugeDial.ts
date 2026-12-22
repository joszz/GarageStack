/**
 * The 270° dial the overview's gauges share, opening at the bottom. Bearings are in degrees from
 * the top, clockwise: the arc runs from -135 (empty) through 0 to +135 (full).
 */
export interface Dial {
  cx: number
  cy: number
  r: number
}

/** The speedometer's dial in the overview's corner, in a 100 by 92 box. */
export const DIAL_VIEWBOX = '0 0 100 92'
export const GAUGE_DIAL: Dial = { cx: 50, cy: 48, r: 36 }

/**
 * The charge ring around the car, in a square box of its own that the stylesheet sizes around the
 * tyre labels: the circle fills the box, less half its 3.6-wide stroke.
 */
export const CHARGE_RING_VIEWBOX = '0 0 200 200'
export const CHARGE_RING: Dial = { cx: 100, cy: 100, r: 98.2 }

const START_DEG = -135
const SWEEP_DEG = 270

export interface Point {
  x: number
  y: number
}

/** The point at `bearingDeg` on a circle of `r` around the dial's centre. */
export function dialPoint(dial: Dial, bearingDeg: number, r = dial.r): Point {
  const rad = (bearingDeg * Math.PI) / 180
  return { x: dial.cx + r * Math.sin(rad), y: dial.cy - r * Math.cos(rad) }
}

/** The whole arc, empty to full: the track, and with a dash offset the part that is filled. */
export function dialArcPath(dial: Dial): string {
  const start = dialPoint(dial, START_DEG)
  const end = dialPoint(dial, START_DEG + SWEEP_DEG)
  return `M ${start.x} ${start.y} A ${dial.r} ${dial.r} 0 1 1 ${end.x} ${end.y}`
}

export function dialArcLength(dial: Dial): number {
  return (SWEEP_DEG / 360) * 2 * Math.PI * dial.r
}

function clampFraction(fraction: number): number {
  return Math.min(1, Math.max(0, fraction))
}

/** The bearing of a share of the dial, 0 to 1. */
export function dialBearing(fraction: number): number {
  return START_DEG + clampFraction(fraction) * SWEEP_DEG
}

/** The dash offset that fills the arc up to a share of the dial, 0 to 1. */
export function dialDashOffset(dial: Dial, fraction: number): number {
  return dialArcLength(dial) * (1 - clampFraction(fraction))
}
