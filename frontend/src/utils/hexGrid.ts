import type { LatLng } from '@/utils/geo'

/**
 * The hexagons My world divides the map into, for drawing them. The server decides which ones a car
 * has been in and names each by its column and row; HexGrid.cs in GarageStack.Core holds the same
 * sums and explains them. Change both together.
 */
export interface HexCell {
  q: number
  r: number
}

const EARTH_RADIUS_M = 6_378_137
const SQRT3 = Math.sqrt(3)
// The side of a hexagon that covers 1 km².
const GROUND_SIDE_M = Math.sqrt(2_000_000 / (3 * SQRT3))
// How wide the whole world is at zoom 0, in metres a pixel.
const METRES_PER_PIXEL = (2 * Math.PI * EARTH_RADIUS_M) / 256

/** The side of a cell on the web Mercator plane, for a grid true to size at `gridLatitude`. */
export function hexSide(gridLatitude: number): number {
  return GROUND_SIDE_M / Math.cos((gridLatitude * Math.PI) / 180)
}

function project([latitude, longitude]: LatLng): [number, number] {
  return [
    (EARTH_RADIUS_M * longitude * Math.PI) / 180,
    EARTH_RADIUS_M * Math.log(Math.tan(Math.PI / 4 + (latitude * Math.PI) / 360)),
  ]
}

function unproject(x: number, y: number): LatLng {
  return [
    ((2 * Math.atan(Math.exp(y / EARTH_RADIUS_M)) - Math.PI / 2) * 180) / Math.PI,
    ((x / EARTH_RADIUS_M) * 180) / Math.PI,
  ]
}

const centre = ({ q, r }: HexCell, side: number): [number, number] => [
  side * SQRT3 * (q + r / 2),
  side * 1.5 * r,
]

function cellAt(x: number, y: number, side: number): HexCell {
  const q = ((SQRT3 / 3) * x - y / 3) / side
  const r = ((2 / 3) * y) / side
  const s = -q - r
  let rq = Math.round(q)
  let rr = Math.round(r)
  const rs = Math.round(s)
  const [dq, dr, ds] = [Math.abs(rq - q), Math.abs(rr - r), Math.abs(rs - s)]
  if (dq > dr && dq > ds) rq = -rr - rs
  else if (dr > ds) rr = -rq - rs
  // Rounding can leave -0, which is another key than 0 in a test and the same number on the map.
  return { q: rq + 0, r: rr + 0 }
}

/** The cell a position lies in. */
export function cellOf(position: LatLng, side: number): HexCell {
  return cellAt(...project(position), side)
}

/** The bigger cell, `factor` times as wide, a cell's middle lies in: for a map zoomed out. */
export function parentCell(cell: HexCell, side: number, factor: number): HexCell {
  return factor === 1 ? cell : cellAt(...centre(cell, side), side * factor)
}

/** The middle of a cell. */
export function cellCentre(cell: HexCell, side: number): LatLng {
  return unproject(...centre(cell, side))
}

/** The six corners of a cell, from its top round to the right. */
export function cellCorners(cell: HexCell, side: number): LatLng[] {
  const [x, y] = centre(cell, side)
  return Array.from({ length: 6 }, (_, i) => {
    const angle = Math.PI / 2 - (Math.PI / 3) * i
    return unproject(x + side * Math.cos(angle), y + side * Math.sin(angle))
  })
}

// The neighbour across each edge, the edge from corner i to i + 1.
const ACROSS: readonly HexCell[] = [
  { q: 0, r: 1 },
  { q: 1, r: 0 },
  { q: 1, r: -1 },
  { q: 0, r: -1 },
  { q: -1, r: 0 },
  { q: -1, r: 1 },
]

/** The outline round a group of cells: every edge with a cell of the group on one side only. */
export function outlineOf(cells: readonly HexCell[], side: number): [LatLng, LatLng][] {
  const inside = new Set(cells.map(({ q, r }) => `${q},${r}`))
  return cells.flatMap((cell) => {
    const corners = cellCorners(cell, side)
    return ACROSS.flatMap(({ q, r }, i): [LatLng, LatLng][] =>
      inside.has(`${cell.q + q},${cell.r + r}`) ? [] : [[corners[i]!, corners[(i + 1) % 6]!]],
    )
  })
}

/**
 * How many times wider the cells are drawn at `zoom`, so each stays at least `minPixels` across: a
 * car's whole country is thousands of cells of a pixel or two.
 */
export function cellFactor(zoom: number, side: number, minPixels = 9): number {
  const pixels = (side * SQRT3) / (METRES_PER_PIXEL / 2 ** zoom)
  return 2 ** Math.max(0, Math.ceil(Math.log2(minPixels / pixels)))
}
