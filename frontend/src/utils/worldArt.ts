import type { StampStyle, WorldFeat, WorldStamp } from '@/services/worldApi'
import areas1 from '@/assets/world/badges/areas-1.svg'
import areas2 from '@/assets/world/badges/areas-2.svg'
import areas3 from '@/assets/world/badges/areas-3.svg'
import chargeAway from '@/assets/world/badges/charge-away.svg'
import coastBadge from '@/assets/world/badges/coast.svg'
import distance1 from '@/assets/world/badges/distance-1.svg'
import distance2 from '@/assets/world/badges/distance-2.svg'
import distance3 from '@/assets/world/badges/distance-3.svg'
import highest from '@/assets/world/badges/highest.svg'
import longTrip from '@/assets/world/badges/long-trip.svg'
import region from '@/assets/world/badges/region.svg'
import towns from '@/assets/world/badges/towns.svg'
import border from '@/assets/world/scenes/border.svg'
import classic from '@/assets/world/scenes/classic.svg'
import coast from '@/assets/world/scenes/coast.svg'
import debut from '@/assets/world/scenes/debut.svg'
import mountain from '@/assets/world/scenes/mountain.svg'
import night from '@/assets/world/scenes/night.svg'
import reunion from '@/assets/world/scenes/reunion.svg'

/** The badges that have a picture and a name of their own (world.badges in the locales). */
export type WorldBadgeId =
  | 'areas1'
  | 'areas2'
  | 'areas3'
  | 'distance1'
  | 'distance2'
  | 'distance3'
  | 'longTrip'
  | 'highest'
  | 'coast'
  | 'region'
  | 'chargeAway'
  | 'towns'

export const BADGE_PICTURES: Readonly<Record<WorldBadgeId, string>> = {
  areas1,
  areas2,
  areas3,
  distance1,
  distance2,
  distance3,
  longTrip,
  highest,
  coast: coastBadge,
  region,
  chargeAway,
  towns,
}

/** What a stamp shows for each style. */
export const STAMP_SCENES: Readonly<Record<StampStyle, string>> = {
  classic,
  coast,
  mountain,
  night,
  border,
  debut,
  reunion,
}

// The first two steps have a picture each; every one from the third on shares the last.
const step = (value: number | null, second: number, third: number) =>
  (value ?? 0) >= third ? 3 : (value ?? 0) >= second ? 2 : 1

/** Which badge a feat is: the steps of a kind that counts up look different. */
export function badgeOf({ kind, value }: Pick<WorldFeat, 'kind' | 'value'>): WorldBadgeId {
  if (kind === 'areas') return `areas${step(value, 1_000, 2_500)}`
  if (kind === 'distance') return `distance${step(value, 5_000, 10_000)}`
  return kind
}

/** What a badge is about: how far the car drove, or where it got to. */
export type BadgeGroup = 'road' | 'places'

const ROAD_BADGES: ReadonlySet<WorldFeat['kind']> = new Set(['distance', 'longTrip', 'chargeAway'])

export const badgeGroup = ({ kind }: Pick<WorldFeat, 'kind'>): BadgeGroup =>
  ROAD_BADGES.has(kind) ? 'road' : 'places'

// A stamp's pair of inks, each town the next pair, so no two beside one another look the same.
const INKS = 6

export function inkOf(inkIndex: number): string {
  return `ink-${(inkIndex % INKS) + 1}`
}

/** A steady number from a text: the same town always gets the same tilt and the same worn spots. */
export function seedOf(text: string): number {
  let hash = 7
  for (const letter of text) hash = (hash * 31 + (letter.codePointAt(0) ?? 0)) % 2_147_483_647
  return hash || 1
}

/** Numbers from 0 to 1 that look random and come out the same for the same seed. */
export function steadyRandom(seed: number): () => number {
  let state = seed
  return () => {
    state = (state * 16_807) % 2_147_483_647
    return state / 2_147_483_647
  }
}

/** The places a rubber stamp left no ink, as ellipses in a mask over a drawing 250 units wide. */
export function wornSpots(seed: number, count: number) {
  const random = steadyRandom(seed)
  return Array.from({ length: count }, () => {
    const [cx, cy] = [Math.round(random() * 230 - 115), Math.round(random() * 230 - 115)]
    return {
      cx,
      cy,
      rx: +(0.6 + random() * 2.2).toFixed(1),
      ry: +(0.5 + random() * 1.2).toFixed(1),
      transform: `rotate(${Math.round(random() * 180)} ${cx} ${cy})`,
    }
  })
}

export type Line = readonly (readonly [number, number])[]

interface Box {
  x: number
  y: number
  width: number
  height: number
}

/**
 * Fits positions into a box, and gives back what turns lines into an SVG path in it: north up, and
 * a degree of longitude as short as it is at that latitude. `close` joins a line's ends, for a
 * boundary.
 */
export function fitTo(lines: readonly Line[], box: Box) {
  const all = lines.flat()
  const latitudes = all.map(([latitude]) => latitude)
  const [south, north] = [Math.min(...latitudes), Math.max(...latitudes)]
  const scale = Math.cos((((south + north) / 2) * Math.PI) / 180)
  const across = all.map(([, longitude]) => longitude * scale)
  const [west, east] = [Math.min(...across), Math.max(...across)]
  // A straight road north has no width, and a single point no size at all.
  const size = Math.min(
    box.width / Math.max(east - west, 1e-6),
    box.height / Math.max(north - south, 1e-6),
  )
  const left = box.x + (box.width - (east - west) * size) / 2
  const top = box.y + (box.height - (north - south) * size) / 2
  const at = ([latitude, longitude]: readonly [number, number]) =>
    `${(left + (longitude * scale - west) * size).toFixed(1)} ${(top + (north - latitude) * size).toFixed(1)}`

  return (shape: readonly Line[], close = false) =>
    shape
      .filter((line) => line.length > 0)
      .map((line) => `M${line.map(at).join('L')}${close ? 'Z' : ''}`)
      .join('')
}

/** {@link fitTo} for lines that fill the box themselves. */
export function shapePath(lines: readonly Line[], box: Box, close = false): string {
  return lines.flat().length === 0 ? '' : fitTo(lines, box)(lines, close)
}

/** Whether a position lies inside a boundary of one or more rings. */
export function insideOutline(
  [latitude, longitude]: readonly [number, number],
  rings: readonly Line[],
): boolean {
  let inside = false
  for (const ring of rings) {
    ring.forEach(([aLat, aLon], i) => {
      const [bLat, bLon] = ring[(i || ring.length) - 1]!
      if (
        aLat > latitude !== bLat > latitude &&
        longitude < ((bLon - aLon) * (latitude - aLat)) / (bLat - aLat) + aLon
      ) {
        inside = !inside
      }
    })
  }
  return inside
}

/**
 * The stamp worth looking back on today: of a trip made around this day in an earlier year, the
 * oldest first, or else about a month ago. Null when there is none.
 */
export function memoryOf(
  stamps: readonly WorldStamp[],
  now: Date,
): { stamp: WorldStamp; years: number } | null {
  const daysOff = (stamp: WorldStamp, years: number) => {
    const then = new Date(stamp.startedAt)
    then.setFullYear(then.getFullYear() + years)
    return Math.abs(then.getTime() - now.getTime()) / 86_400_000
  }
  const anniversaries = stamps
    .map((stamp) => ({
      stamp,
      years: now.getFullYear() - new Date(stamp.startedAt).getFullYear(),
    }))
    .filter(({ stamp, years }) => years > 0 && daysOff(stamp, years) <= 3)
    .sort((a, b) => b.years - a.years)
  if (anniversaries[0]) return anniversaries[0]

  const lastMonth = stamps.find((stamp) => {
    const days = daysOff(stamp, 0)
    return new Date(stamp.startedAt) < now && days >= 27 && days <= 34
  })
  return lastMonth ? { stamp: lastMonth, years: 0 } : null
}

// Turkish and Azeri tell a dotted i from a dotless one in capitals too.
const CAPITALS: Readonly<Record<string, string>> = { TR: 'tr', AZ: 'az' }

/**
 * Text as a stamp has it, in the capitals of the country the name is from; `spaced` is false for a
 * script whose letters join up.
 */
export function stampLetters(
  text: string,
  countryCode: string | null = null,
): { text: string; spaced: boolean } {
  return {
    text: text.toLocaleUpperCase(CAPITALS[countryCode ?? ''] ?? 'en'),
    spaced: /^[\p{Script=Latin}\p{Script=Greek}\p{Script=Cyrillic}\P{L}]*$/u.test(text),
  }
}

/** A letter size that has `text` fit `width`, given how wide its letters run on average. */
export function fitLetters(text: string, width: number, largest: number, smallest = 8): number {
  const letters = Math.max([...text].length, 1)
  return Math.max(smallest, Math.min(largest, +(width / (letters * 0.76)).toFixed(1)))
}
