/** The drawing's own height; it is scaled to the page from there. */
export const SKYLINE_HEIGHT = 200

/** The buildings from left to right: how wide and how high, with a gap in front where there is one. */
const BUILDINGS: readonly (readonly [width: number, height: number, gap?: number])[] = [
  [70, 62],
  [46, 104],
  [84, 78],
  [38, 138],
  [66, 92, 12],
  [90, 56],
  [44, 122],
  [30, 164],
  [58, 98],
  [96, 66, 18],
  [52, 112],
  [74, 82],
  [36, 148],
  [62, 104],
  [88, 60, 14],
  [48, 126],
  [40, 90],
  [78, 72],
  [34, 156],
  [60, 108, 10],
  [92, 64],
  [50, 118],
  [70, 86],
  [75, 58],
]

export interface Window {
  x: number
  y: number
}

const WINDOW_GAP_X = 12
const WINDOW_GAP_Y = 16

const placed = BUILDINGS.reduce<{ x: number; width: number; height: number }[]>(
  (row, [width, height, gap = 0]) => {
    const before = row[row.length - 1]
    return [...row, { x: (before ? before.x + before.width : 0) + gap, width, height }]
  },
  [],
)

const last = placed[placed.length - 1]!
export const SKYLINE_WIDTH = last.x + last.width

/** The outline of all of them, as one path. */
export const SKYLINE_PATH = `M0 ${SKYLINE_HEIGHT}${placed
  .map(
    ({ x, width, height }) =>
      `H${x}V${SKYLINE_HEIGHT - height}H${x + width}V${SKYLINE_HEIGHT - 20}`,
  )
  .join('')}H${SKYLINE_WIDTH}V${SKYLINE_HEIGHT}Z`

/** The windows with a light on: about one in five, the same ones every time. */
export const LIT_WINDOWS: readonly Window[] = placed.flatMap(({ x, width, height }, building) => {
  const windows: Window[] = []
  const columns = Math.floor((width - 10) / WINDOW_GAP_X)
  const rows = Math.floor((height - 24) / WINDOW_GAP_Y)
  for (let i = 0; i < columns * rows; i++) {
    if ((i * 7 + building * 5 + ((i * i) % 11)) % 5 !== 0) continue
    windows.push({
      x: x + 8 + (i % columns) * WINDOW_GAP_X,
      y: SKYLINE_HEIGHT - height + 10 + Math.floor(i / columns) * WINDOW_GAP_Y,
    })
  }
  return windows
})

/** The size of the drawing the stars are in; it covers the page, whatever its shape. */
export const SKY_SIZE = 1000
const STARS = 150

export interface Star {
  x: number
  y: number
  r: number
}

/**
 * Scattered evenly without a pattern: each next one steps on by an irrational share of the sky (the
 * R2 sequence), so they neither line up nor clump, and are the same ones every time.
 */
export const STARRY_SKY: readonly Star[] = Array.from({ length: STARS }, (_, i) => ({
  x: Math.round(((0.5 + i * 0.7548776662) % 1) * SKY_SIZE),
  y: Math.round(((0.5 + i * 0.5698402909) % 1) * SKY_SIZE),
  r: 0.5 + ((i * 37) % 10) / 10,
}))
