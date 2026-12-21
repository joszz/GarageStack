/**
 * The dial the overview's gauges share (the speedometer while driving, the charge gauge while
 * plugged in): a 270° arc in a 100 by 92 box, opening at the bottom. Bearings are in degrees from
 * the top, clockwise: the arc runs from -135 (empty) through 0 to +135 (full).
 */
export const DIAL_VIEWBOX = '0 0 100 92'
export const DIAL_CX = 50
export const DIAL_CY = 48
export const DIAL_R = 36
export const DIAL_ARC_LENGTH = 1.5 * Math.PI * DIAL_R

/**
 * The wide dial a phone's charge gauge uses, spanning the width above the car: a half circle in a
 * 200 by 108 box, running left to right over the top. Its fill takes the same dash offset form.
 */
export const WIDE_DIAL_VIEWBOX = '0 0 200 108'
export const WIDE_DIAL_R = 88
export const WIDE_DIAL_ARC_LENGTH = Math.PI * WIDE_DIAL_R
export const WIDE_DIAL_ARC_PATH = `M ${100 - WIDE_DIAL_R} 100 A ${WIDE_DIAL_R} ${WIDE_DIAL_R} 0 0 1 ${100 + WIDE_DIAL_R} 100`

/** The dash offset that fills the wide arc up to a share of it, 0 to 1. */
export function wideDialDashOffset(fraction: number): number {
  return WIDE_DIAL_ARC_LENGTH * (1 - clampFraction(fraction))
}

const START_DEG = -135
const SWEEP_DEG = 270

export interface Point {
  x: number
  y: number
}

/** The point at `bearingDeg` on a circle of `r` around the dial's centre. */
export function dialPoint(bearingDeg: number, r = DIAL_R): Point {
  const rad = (bearingDeg * Math.PI) / 180
  return { x: DIAL_CX + r * Math.sin(rad), y: DIAL_CY - r * Math.cos(rad) }
}

/** The whole arc, empty to full: the track, and with a dash offset the part that is filled. */
export const DIAL_ARC_PATH = (() => {
  const start = dialPoint(START_DEG)
  const end = dialPoint(START_DEG + SWEEP_DEG)
  return `M ${start.x} ${start.y} A ${DIAL_R} ${DIAL_R} 0 1 1 ${end.x} ${end.y}`
})()

function clampFraction(fraction: number): number {
  return Math.min(1, Math.max(0, fraction))
}

/** The bearing of a share of the dial, 0 to 1. */
export function dialBearing(fraction: number): number {
  return START_DEG + clampFraction(fraction) * SWEEP_DEG
}

/** The dash offset that fills the arc up to a share of the dial, 0 to 1. */
export function dialDashOffset(fraction: number): number {
  return DIAL_ARC_LENGTH * (1 - clampFraction(fraction))
}
