import { bothSides, type CarOpening } from './drawing'

// The parts of a car that open, each drawn as it looks standing open: what comes into view behind
// it, and the panel itself in a .car-panel--* group, which carDiagram.css starts from closed when
// the part opens. Only a window is not: it is lit up. The numbers are those of a car centred on 0,0
// (see CENTRED_BOX).

type Point = readonly [x: number, y: number]
type Motion = 'door' | 'scissor' | 'bonnet' | 'hatch' | 'lid' | 'sunroof'

const round = (n: number) => String(Math.round(n * 100) / 100)

/** A path from numbers and letters, the numbers rounded to what an SVG needs. */
const d = (strings: TemplateStringsArray, ...values: number[]) =>
  strings.reduce((path, text, i) => path + round(values[i - 1]!) + text)

const path = (paint: string, shape: string) => `<path class="car-svg-${paint}" d="${shape}"/>`

/** How each panel stands open, from how it lies closed. */
const OPEN: Record<Motion, string> = {
  door: 'rotate(-62)',
  scissor: 'rotate(-20) scale(1 0.46)',
  bonnet: 'scale(1 0.4)',
  hatch: '',
  lid: 'scale(1 0.4)',
  sunroof: '',
}

/** A panel standing open on its hinge, which is at 0,0 for the group the stylesheet moves. */
function panel(motion: Motion, [x, y]: Point, art: string): string {
  const at = `${round(x)} ${round(y)}`
  const back = `${round(-x)} ${round(-y)}`
  return `<g transform="translate(${at}) ${OPEN[motion]}"><g class="car-panel car-panel--${motion}"><g transform="translate(${back})">${art}</g></g></g>`
}

/** The same part on the car's left. */
const mirrored = (right: string) => `<g transform="scale(-1 1)">${right}</g>`

interface DoorShape {
  /** How far out the car's side is, from its middle. */
  side: number
  /** Where the door begins and ends down the car; it is hinged where it begins. */
  from: number
  to: number
  /** How far in from the side its window meets the roof, where it begins and where it ends. */
  window: readonly [begin: number, end: number]
  /** The paint of the window. */
  glass?: string
  /** The mirror, on a front door: it goes along with it. */
  mirror?: string
}

/** A door on the car's right, swung out, with the sill and the seat it leaves in view. */
function door({ side: s, from: a, to: b, window, glass = 'glass', mirror = '' }: DoorShape) {
  const begin = s - window[0]
  const end = s - window[1]
  const behind = [
    path(
      'pillar',
      d`M${s},${a}L${s},${b}L${end},${b - 1}C${end + 0.2},${b - 13} ${begin - 2.2},${a + 11} ${begin},${a + 1}Z`,
    ),
    path(
      'cabin',
      d`M${end - 0.4},${b - 20}L${end + 3},${b - 20}C${end + 4.8},${b - 20} ${end + 5.6},${b - 19} ${end + 5.6},${b - 17.4}L${end + 5.6},${b - 4.6}C${end + 5.6},${b - 3} ${end + 4.8},${b - 2} ${end + 3},${b - 2}L${end - 0.4},${b - 2}Z`,
    ),
    path('body', d`M${s},${a}L${s},${b}L${s - 2},${b}L${s - 2},${a}Z`),
    path('shade', d`M${s - 1},${a}L${s - 1},${b}L${s - 2},${b}L${s - 2},${a}Z`),
  ]
  const art = [
    path(
      'body',
      d`M${s + 0.2},${a}C${s},${a + 12} ${s},${b - 12} ${s + 0.2},${b}L${s - 4},${b - 0.4}L${s - 4},${a + 0.6}Z`,
    ),
    path(
      'shade',
      d`M${s + 0.2},${a}C${s},${a + 12} ${s},${b - 12} ${s + 0.2},${b}L${s - 1.2},${b - 0.2}C${s - 1.4},${b - 12} ${s - 1.4},${a + 12} ${s - 1.2},${a + 0.2}Z`,
    ),
    path(
      'dark',
      d`M${s - 4},${a + 0.8}L${s - 4},${b - 0.4}L${end - 0.6},${b - 1}C${end - 0.4},${b - 13} ${begin - 2.8},${a + 11} ${begin - 0.6},${a + 0.8}Z`,
    ),
    path(
      `${glass} car-door-glass`,
      d`M${s - 4.4},${a + 2.6}L${s - 4.4},${b - 2.6}L${end + 0.7},${b - 3}C${end + 0.9},${b - 14} ${begin - 1.4},${a + 12} ${begin + 0.7},${a + 2.6}Z`,
    ),
    path(
      'gloss',
      d`M${s - 4.4},${b - 13}L${s - 4.4},${b - 8}L${end + 0.7},${b - 11}L${end + 0.8},${b - 15}Z`,
    ),
    path(
      'highlight',
      d`M${s - 3.4},${a + 1}L${s - 3.4},${b - 0.8}L${s - 4.1},${b - 0.8}L${s - 4.1},${a + 1}Z`,
    ),
    path('highlight', d`M${s - 2.4},${b - 9}h1v5.6h-1Z`),
  ]
  return behind.join('') + panel('door', [s - 1.5, a + 0.8], art.join('') + mirror)
}

/** The doors on both sides: the right ones, and the same ones on the left. */
export function doors(front: DoorShape, rear: DoorShape): Partial<Record<CarOpening, string>> {
  const [fr, rr] = [door(front), door(rear)]
  return { doorRl: mirrored(rr), doorRr: rr, doorFl: mirrored(fr), doorFr: fr }
}

interface WindowShape {
  /** Where its glass begins and ends down the car. */
  from: number
  to: number
  /** How far from the car's middle it meets the roof: where it begins, halfway, and where it ends. */
  roof: readonly [number, number, number]
  /** How far from the car's middle it meets the door, at the same three. */
  door: readonly [number, number, number]
}

/**
 * An open window on the car's right. From above the gap is a sliver, as dark as the glass, so it is
 * lit up instead of drawn as it looks: its glow, the window itself and the bright line down it.
 */
function sideWindow({ from: a, to: b, roof, door: sill }: WindowShape) {
  // The pillars lean back, so a window reaches further back at the door than at the roof.
  const lean = 1.4
  const bend = ([begin, half, end]: WindowShape['roof']) => 2 * half - (begin + end) / 2
  const middle = (a + b) / 2
  const shape = d`M${roof[0]},${a}Q${bend(roof)},${middle} ${roof[2]},${b}L${sill[2]},${b + lean}Q${bend(sill)},${middle + lean} ${sill[0]},${a + lean}Z`
  const x = (i: 0 | 1 | 2) => roof[i] + (sill[i] - roof[i]) * 0.55
  const core = d`M${x(0)},${a + 5}Q${bend([x(0), x(1), x(2)])},${middle} ${x(2)},${b - 2.4}`
  return `<path class="car-window-glow" d="${shape}"/><path class="car-window" d="${shape}"/><path class="car-window-core" d="${core}"/>`
}

/** The windows on both sides, those of the rear doors only on a car that has them. */
export function windows(
  front: WindowShape,
  rear?: WindowShape,
): Partial<Record<CarOpening, string>> {
  const fr = sideWindow(front)
  const rr = rear && sideWindow(rear)
  return {
    windowFl: mirrored(fr),
    windowFr: fr,
    ...(rr && { windowRl: mirrored(rr), windowRr: rr }),
  }
}

/** A lid raised at the end away from its hinge, over the shadow it throws on what is under it. */
function raised(
  motion: 'bonnet' | 'lid',
  shape: string,
  art: string,
  hinge: number,
  under: string,
) {
  const shadow = `<g transform="translate(0 ${hinge}) scale(1 0.5) translate(0 ${-hinge})">${path('pillar', shape)}</g>`
  return (
    path('pillar', shape) + under + shadow + panel(motion, [0, hinge], path('accent', shape) + art)
  )
}

/** The bonnet, up over what is under it. `shape` is its outline, `art` what is pressed into it. */
export function bonnet(shape: string, art: string, hinge: number) {
  const bay = [
    path(
      'cabin',
      'M2,-85.4L15.6,-84.6C17.2,-84.4 18.2,-83.6 18.8,-82.2L22.4,-72C23,-70.4 22,-69.2 20.4,-69.2L2,-69.2Z',
    ),
    path(
      'gloss',
      'M4.4,-82.8L14.8,-82.2L15.8,-79.6L4.4,-79.6ZM4.4,-77.4L16.8,-77.4L18,-74.4L4.4,-74.4Z',
    ),
    path('highlight', 'M26,-76.4a2.6,2.6 0 1 0 0.01,0Z'),
  ]
  return raised('bonnet', shape, art, hinge, bothSides(bay.join('')))
}

/** A boot lid of its own, up over an open boot. */
export function bootLid(shape: string, art: string, hinge: number, floor: string) {
  return raised('lid', shape, art, hinge, path('cabin', floor))
}

/** A tailgate, up and reaching out over the bumper: hinged where the roof ends, `half` as wide. */
export function hatch(hinge: number, half: number, glass = 'glass') {
  const [a, w, b] = [hinge, half, 111]
  const skin = d`M0,${a}L${w - 1.6},${a}C${w + 0.4},${a + 10} ${w + 1.6},${a + 22} ${w + 1.8},${b - 14}C${w + 1.8},${b - 5} ${w - 1.4},${b - 1.6} ${w - 7},${b - 0.8}C14,${b} 7,${b + 0.2} 0,${b + 0.2}C-7,${b + 0.2} -14,${b} ${7 - w},${b - 0.8}C${1.4 - w},${b - 1.6} ${-w - 1.8},${b - 5} ${-w - 1.8},${b - 14}C${-w - 1.6},${a + 22} ${-w - 0.4},${a + 10} ${1.6 - w},${a}Z`
  const under = d`M${w + 3},${a + 8}L${w + 5},${b - 22}C${w + 5},${b - 14} ${w + 1},${b - 11} ${w - 6},${b - 10.4}L${6 - w},${b - 10.4}C${-w - 1},${b - 11} ${-w - 5},${b - 14} ${-w - 5},${b - 22}L${-w - 3},${a + 8}Z`
  const spoiler = d`M0,${a}L${w - 1.6},${a}C${w - 0.8},${a + 3} ${w - 0.4},${a + 6} ${w},${a + 9}C20,${a + 10.8} 10,${a + 11.2} 0,${a + 11.2}C-10,${a + 11.2} -20,${a + 10.8} ${-w},${a + 9}C${0.4 - w},${a + 6} ${0.8 - w},${a + 3} ${1.6 - w},${a}Z`
  const right = [
    path(
      glass,
      d`M-0.1,${a + 12.4}C10,${a + 12.4} 20,${a + 12} ${w - 3},${a + 10.6}C${w - 1.8},${a + 16} ${w - 1.2},${a + 21} ${w - 1.4},${a + 25}C${w - 1.6},${a + 27.4} ${w - 3},${a + 28.2} ${w - 5.6},${a + 28.4}C18,${a + 29} 9,${a + 29.2} -0.1,${a + 29.2}Z`,
    ),
    path(
      'red',
      d`M${w + 1.4},${b - 13.6}L${w - 9},${b - 12.6}L${w - 9},${b - 10}L${w + 1.2},${b - 9.4}Z`,
    ),
  ]
  const middle = [
    path('dark', d`M-9,${b - 7.4}L9,${b - 7.4}L8,${b - 2.6}L-8,${b - 2.6}Z`),
    path('dark', d`M0,${b - 14.2}a2.4,2.4 0 1 0 0.01,0Z`),
    path('highlight', d`M0,${b - 13.5}a1.7,1.7 0 1 0 0.01,0Z`),
    path('gloss', d`M-20,${a + 12}L-12,${a + 12.3}L-3,${a + 29.1}L-12,${a + 28.8}Z`),
  ]
  const art =
    path('body', skin) + path('accent', spoiler) + bothSides(right.join('')) + middle.join('')
  return path('shade', under) + path('shade', under) + panel('hatch', [0, hinge], art)
}

/** A door that swings up at its front, as the Cyberster's do: from above it all but folds away. */
export function scissorDoor(skin: string, art: string, hinge: Point, gap: string, sill: string) {
  const behind = path('pillar', gap) + path('body', sill)
  return behind + panel('scissor', hinge, path('body', skin) + art)
}

/** That door on both sides. */
export const onBothSides = (right: string) => ({ doorFl: mirrored(right), doorFr: right })

/** A sunroof slid back, from `from` to `to` down the car, over the cabin it leaves in view. */
export function sunroof(half: number, from: number, to: number, glass = 'glass') {
  const slide = (to - from) * 0.7
  const pane = (a: number, b: number, w: number) =>
    d`M-0.1,${a}C${w * 0.45},${a} ${w * 0.75},${a + 0.5} ${w - 2.2},${a + 1.4}C${w - 0.7},${a + 1.8} ${w},${a + 2.8} ${w},${a + 4.4}L${w},${b - 2.4}C${w},${b - 0.8} ${w - 0.8},${b} ${w - 2.4},${b}L-0.1,${b}Z`
  const seat = path(
    'cabin',
    d`M${half * 0.18},${to}L${half * 0.18},${to - 9}C${half * 0.18},${to - 12} ${half * 0.26},${to - 13} ${half * 0.36},${to - 13}L${half * 0.7},${to - 13}C${half * 0.8},${to - 13} ${half * 0.88},${to - 12} ${half * 0.88},${to - 9}L${half * 0.88},${to}Z`,
  )
  const rim = path('highlight', pane(from, to, half)) + path('pillar', pane(from + 1, to, half - 1))
  const art =
    path('highlight', pane(from + slide, to + slide, half)) +
    path(glass, pane(from + slide + 0.9, to + slide - 0.9, half - 0.9))
  const gloss = path(
    'gloss',
    d`M${-half * 0.7},${from + slide + 1.6}L${-half * 0.35},${from + slide + 1.2}L${half * 0.4},${to + slide - 1}L${-half * 0.05},${to + slide - 1}Z`,
  )
  return bothSides(rim + seat) + panel('sunroof', [0, 0], bothSides(art) + gloss)
}
