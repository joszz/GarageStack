import type { VisitedPlace } from '@/services/visitedPlacesApi'
import { COMMUTE_PLACE_ICONS, commutePlaceName } from '@/utils/commutePlaces'
import { addressLabel, coordinateLabel } from '@/utils/places'
import { formatDurationMs } from '@/utils/tripRows'

type Translate = (key: string, params?: Record<string, unknown>) => string

/** The saved place's name, else its address, else its coordinates. */
export function visitedPlaceName(place: VisitedPlace, t: Translate): string {
  if (place.saved) return commutePlaceName(place.saved, t)
  return addressLabel(place.address) ?? coordinateLabel(place.latitude, place.longitude)
}

export function visitedPlaceIcon(place: VisitedPlace): string {
  return place.saved ? COMMUTE_PLACE_ICONS[place.saved.kind] : 'location-dot'
}

/** Whether a place answers to what was typed: every word of it, in its name or its address. */
export function matchesPlaceSearch(place: VisitedPlace, search: string, t: Translate): boolean {
  const text = `${visitedPlaceName(place, t)} ${addressLabel(place.address) ?? ''}`.toLowerCase()
  return search
    .toLowerCase()
    .split(/\s+/)
    .every((word) => text.includes(word))
}

const MINUTES_PER_DAY = 24 * 60

/** How long the car stood somewhere: as a trip's duration, and in whole days from two days on. */
export function formatStay(minutes: number, t: Translate): string {
  return minutes < 2 * MINUTES_PER_DAY
    ? formatDurationMs(minutes * 60_000, t)
    : t('visitedPlaces.days', { n: Math.round(minutes / MINUTES_PER_DAY) })
}

/** A place's circle on the map, in pixels: a wider one for more visits, up to a limit. */
export function placeRadius(visits: number): number {
  return Math.min(5 + 1.5 * Math.sqrt(visits), 16)
}
