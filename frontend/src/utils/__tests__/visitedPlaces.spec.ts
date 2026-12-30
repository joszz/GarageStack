import { describe, expect, it } from 'vitest'
import { visitedPlace } from '@/services/__tests__/visitedPlaceFixtures'
import {
  formatStay,
  matchesPlaceSearch,
  placeRadius,
  visitedPlaceIcon,
  visitedPlaceName,
} from '../visitedPlaces'

// Answers with the key and its values, which is all these tests read.
const t = (key: string, named?: Record<string, unknown>) =>
  named ? `${key} ${Object.values(named).join(' ')}` : key

describe('visited places', () => {
  it('names a place by what it was saved as, else its address, else its coordinates', () => {
    const home = visitedPlace({ saved: { id: 1, kind: 'home', label: null } })

    expect(visitedPlaceName(home, t)).toBe('tripLog.places.kind.home')
    expect(visitedPlaceIcon(home)).toBe('house')
    expect(visitedPlaceName(visitedPlace(), t)).toBe('Dorpsstraat 1, Utrecht')
    expect(visitedPlaceName(visitedPlace({ address: null }), t)).toBe('52.09070, 5.12150')
    expect(visitedPlaceIcon(visitedPlace())).toBe('location-dot')
  })

  it('finds a place by any words of its name and address', () => {
    const garage = visitedPlace({ saved: { id: 2, kind: 'other', label: 'Garage Jansen' } })

    expect(matchesPlaceSearch(garage, '', t)).toBe(true)
    expect(matchesPlaceSearch(garage, 'utrecht jansen', t)).toBe(true)
    expect(matchesPlaceSearch(garage, 'jansen zwolle', t)).toBe(false)
  })

  it('writes a stay as hours, and as days from two days on', () => {
    expect(formatStay(90, t)).toBe('trips.durationHoursMinutes 1 30')
    expect(formatStay(47 * 60, t)).toBe('trips.durationHoursMinutes 47 0')
    expect(formatStay(5.2 * 24 * 60, t)).toBe('visitedPlaces.days 5')
  })

  it('draws a place visited more often wider, up to a limit', () => {
    expect(placeRadius(9)).toBeGreaterThan(placeRadius(1))
    expect(placeRadius(10_000)).toBe(16)
  })
})
