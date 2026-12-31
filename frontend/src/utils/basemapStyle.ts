import type { Locale, Theme } from '@/stores/settingsShared'
import { contrastOn, luminance, parseColor } from '@/utils/color'
import { localeLanguage } from '@/utils/locale'

/**
 * A MapLibre style document, typed only as far as this module touches it. The full
 * StyleSpecification comes from maplibre-gl, which is loaded lazily - keeping the shape
 * structural here means the style can be fetched and localized without pulling that bundle in.
 */
export interface StyleLayer {
  id: string
  type: string
  layout?: Record<string, unknown>
  paint?: Record<string, unknown>
  [key: string]: unknown
}

export interface MapStyle {
  layers?: StyleLayer[]
  [key: string]: unknown
}

/**
 * How every map in the app looks: toned to the app theme (dark or light), or the full-colour map
 * whatever the theme. One value for all of them, so the dashboard's card and the map page can
 * never disagree.
 */
export type BasemapVariant = Theme | 'colorful'

export function basemapVariant(theme: Theme, colorful: boolean): BasemapVariant {
  return colorful ? 'colorful' : theme
}

// The styles themselves live apart, so the service worker can name their hosts.
export { BASEMAP_STYLE_URLS } from './basemapStyleUrls'

/** Vector tiles overzoom cleanly, but past this the data has nothing left to add. */
export const VECTOR_MAX_ZOOM = 20

/**
 * Rewrites label layers to prefer the name in the UI language, falling back to whatever the
 * style already asked for (which is the local name for most of the world). OpenStreetMap carries
 * `name:<language>` tags per feature, so this is the one thing a vector basemap can do that a
 * pre-rendered raster tile cannot: the same map in Dutch or English without a second tile server.
 *
 * Only expression-valued text-fields are touched. The legacy string form ("{name}") cannot hold
 * a nested expression, and shield layers that label a road by its `ref` have no name to localize.
 */
export function localizeStyleLabels(style: MapStyle, locale: Locale): MapStyle {
  if (!Array.isArray(style.layers)) return style

  const localName = `name:${localeLanguage(locale)}`
  return {
    ...style,
    layers: style.layers.map((layer) => {
      const textField = layer.layout?.['text-field']
      if (!Array.isArray(textField) || !mentionsName(textField)) return layer
      return {
        ...layer,
        layout: {
          ...layer.layout,
          'text-field': ['coalesce', ['get', localName], textField],
        },
      }
    }),
  }
}

// Every OpenMapTiles label layer reads some flavour of the name property (name, name:latin,
// name_en); a layer that reads none of them labels something else entirely and is left alone.
function mentionsName(textField: unknown[]): boolean {
  return JSON.stringify(textField).includes('"name')
}

/** WCAG AA for body text. Map labels are small, so anything under this is genuinely hard to read. */
const MIN_LABEL_CONTRAST = 4.5

// Text tones for a dark and a light basemap, mirroring the app's own --color-text in each theme
// so labels look like they belong to the interface rather than to the tile server.
const LABEL_ON_DARK = '#e2e8f0'
const LABEL_ON_LIGHT = '#1a202c'

/**
 * Lifts unreadable labels to a tone that clears WCAG AA against the basemap's own background, and
 * gives them a halo in that background colour so they stay legible over roads and parks.
 *
 * The dark style this ships with needs it badly: place names are rgb(101,101,101) on a
 * rgb(12,12,12) background (3.4:1) and water names are black with a dark grey halo, which is the
 * light style's styling left in place. The check is contrast-based rather than dark-only, so a
 * style whose labels already read well is returned untouched, whichever way round it is.
 */
export function boostLabelContrast(style: MapStyle): MapStyle {
  if (!Array.isArray(style.layers)) return style

  const background = parseColor(backgroundColorOf(style.layers))
  // Without a background colour there is nothing to measure against, and guessing would risk
  // turning a readable map unreadable.
  if (!background) return style

  const backgroundIsDark = luminance(background) < 0.5
  const target = backgroundIsDark ? LABEL_ON_DARK : LABEL_ON_LIGHT
  const halo = `rgba(${background.r}, ${background.g}, ${background.b}, 0.85)`

  return {
    ...style,
    layers: style.layers.map((layer) => {
      if (layer.type !== 'symbol' || layer.layout?.['text-field'] === undefined) return layer
      const paint = layer.paint ?? {}
      const declared = paint['text-color']
      // An expression means the colour varies with zoom or feature; rewriting it to one flat
      // value would throw away more than it fixes.
      if (declared !== undefined && typeof declared !== 'string') return layer
      // The style spec's default text-color is opaque black, which is why a label with no colour
      // of its own disappears on a dark basemap.
      const current = parseColor(declared ?? '#000000')
      if (!current || contrastOn(current, background) >= MIN_LABEL_CONTRAST) return layer

      const haloWidth = typeof paint['text-halo-width'] === 'number' ? paint['text-halo-width'] : 0
      return {
        ...layer,
        paint: {
          ...paint,
          'text-color': target,
          'text-halo-color': halo,
          'text-halo-width': Math.max(haloWidth, 1),
        },
      }
    }),
  }
}

function backgroundColorOf(layers: StyleLayer[]): string {
  const background = layers.find((layer) => layer.type === 'background')
  const color = background?.paint?.['background-color']
  return typeof color === 'string' ? color : ''
}

// A WebGL context is expensive to create, so the answer is kept for the session: it cannot
// change while the page is open.
let webGlSupport: boolean | null = null

/**
 * Whether this browser can render the vector basemap at all. False in jsdom (so unit tests take
 * the raster path without loading MapLibre), on the odd locked-down browser, and when the GPU
 * process has crashed.
 */
export function supportsWebGl(): boolean {
  if (webGlSupport !== null) return webGlSupport
  try {
    const canvas = document.createElement('canvas')
    webGlSupport = Boolean(canvas.getContext('webgl2') ?? canvas.getContext('webgl'))
  } catch {
    webGlSupport = false
  }
  return webGlSupport
}
