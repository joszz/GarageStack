/**
 * The GarageStack mark: a slanted "GS" in a 64 x 64 box. The S is drawn as a route, with a dot
 * where it starts (top right) and one where it ends (on the G's baseline). The G and the S each
 * take their own colour.
 *
 * This file is the single source of the mark. BrandLogo.vue draws it in the app, and
 * scripts/gen-maskable-icon.mjs builds every icon file from it (logo.svg, favicon-loading.svg,
 * favicon.ico, the PWA and Apple icons and the notification badge). After a change here, run
 * `node scripts/gen-maskable-icon.mjs` in frontend/ and commit the files it writes. The picture beside
 * a link to the repository has a script of its own, scripts/gen-social-preview.mjs.
 *
 * Only erasable TypeScript here: the icon script imports this file with Node's type stripping.
 */

export const MARK_VIEW_BOX = '0 0 64 64'

/**
 * The box the mark's ink fills, stroke widths and dots included. Its middle sits 1.6 units right of
 * the 64-unit box's, so a mark on a tile is moved left by that much to look centred.
 */
export const MARK_INK = { x: 7.3, y: 16.4, width: 52.6, height: 31.2 } as const

/** Moves the mark so its ink is centred in the 64-unit box. */
export const MARK_CENTRING = `translate(${+(32 - MARK_INK.x - MARK_INK.width / 2).toFixed(2)} ${+(32 - MARK_INK.y - MARK_INK.height / 2).toFixed(2)})`

/** The viewBox that crops to the mark's ink, for the mark without a tile. */
export const MARK_INK_VIEW_BOX = `${MARK_INK.x} ${MARK_INK.y} ${MARK_INK.width} ${MARK_INK.height}`

/** Every stroke of the mark has this width, in the 64-unit box. */
export const MARK_STROKE_WIDTH = 6.3

/** Radius of the two route dots. */
export const MARK_DOT_RADIUS = 4.62

/** The G: its outline, and the short spur that makes it a G rather than a C. */
export const MARK_G_PATHS: readonly string[] = [
  'M27.61 42.92 L13.75 42.92 Q9.55 42.92 10.41 38.81 L13.27 25.19 Q14.13 21.08 18.33 21.08 L31.77 21.08',
  'M27.19 42.92 L28.96 34.49 Q29.3 32.84 27.62 32.84 L22.58 32.84',
]

/** The S: one route from the top-right dot, through the S, to the dot on the G's baseline. */
export const MARK_S_PATH =
  'M55.29 21.08 L41.85 21.08 Q37.65 21.08 36.79 25.19 L36.23 27.89 Q35.36 32 39.56 32 L48.8 32 Q53 32 52.13 36.11 L51.57 38.81 Q50.71 42.92 46.51 42.92 L27.19 42.92'

/** Where the route starts and ends. */
export const MARK_DOTS: readonly (readonly [number, number])[] = [
  [55.29, 21.08],
  [27.19, 42.92],
]

/** Colours of the generated icon files. The app itself colours the mark from CSS tokens. */
export const BRAND_COLORS = {
  /** App icon and favicon tile. */
  tile: '#3b82f6',
  /** The loading favicon's tile, shown while the app loads or sends a command. */
  tileBusy: '#d97706',
  /** The G on a tile. */
  onTile: '#ffffff',
  /** The S on the blue tile. */
  routeOnTile: '#bfdbfe',
  /** The S on the loading tile. */
  routeOnBusyTile: '#fde68a',
} as const

/** The mark as SVG markup (no `<svg>` element), with the G and the S in the given colours. */
export function markSvgBody(gColor: string, sColor: string): string {
  const stroke = `fill="none" stroke-width="${MARK_STROKE_WIDTH}" stroke-linejoin="round"`
  const g = MARK_G_PATHS.map((d) => `<path d="${d}" ${stroke} stroke="${gColor}"/>`).join('')
  const s = `<path d="${MARK_S_PATH}" ${stroke} stroke="${sColor}"/>`
  const dots = MARK_DOTS.map(
    ([cx, cy]) => `<circle cx="${cx}" cy="${cy}" r="${MARK_DOT_RADIUS}" fill="${sColor}"/>`,
  ).join('')
  return g + s + dots
}
