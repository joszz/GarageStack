import type { TripLogEntry } from '@/services/tripLogApi'
import { addressLabel, cityName } from '@/utils/places'

// Folds case and accents away, so "zurich" finds "Zürich" and "Den haag" finds "Den Haag".
function fold(text: string): string {
  return text
    .normalize('NFD')
    .replace(/\p{Diacritic}/gu, '')
    .toLocaleLowerCase()
}

/**
 * Whether a trip matches what was typed in the trip log's search: every word has to turn up in
 * the name of the favourite route it is a run of, its notes, or the addresses at either end. An
 * empty search matches every trip.
 */
export function matchesTripSearch(
  entry: TripLogEntry,
  query: string,
  routeName: string | null,
): boolean {
  const words = fold(query).split(/\s+/).filter(Boolean)
  if (words.length === 0) return true
  const text = fold(
    [
      routeName,
      entry.notes,
      addressLabel(entry.startPlace),
      cityName(entry.startPlace),
      addressLabel(entry.endPlace),
      cityName(entry.endPlace),
    ]
      .filter(Boolean)
      .join(' '),
  )
  return words.every((word) => text.includes(word))
}
