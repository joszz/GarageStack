import { describe, it, expect } from 'vitest'
import { matchesTripSearch } from '@/utils/tripLogSearch'
import { logEntry, place } from '@/services/__tests__/tripLogFixtures'

const trip = logEntry({
  notes: 'Client meeting',
  startPlace: place({ road: 'Damrak', houseNumber: '1', city: 'Amsterdam' }),
  endPlace: place({ road: 'Bahnhofstrasse', city: 'Zürich' }),
})

describe('matchesTripSearch', () => {
  it('finds a trip by its route, its notes or the places at either end', () => {
    expect(matchesTripSearch(trip, 'commute', 'Home to Commute office')).toBe(true)
    expect(matchesTripSearch(trip, 'meeting', null)).toBe(true)
    expect(matchesTripSearch(trip, 'damrak', null)).toBe(true)
    expect(matchesTripSearch(trip, 'amsterdam', null)).toBe(true)
  })

  it('ignores case and accents, and needs every word somewhere', () => {
    expect(matchesTripSearch(trip, 'ZURICH', null)).toBe(true)
    expect(matchesTripSearch(trip, 'client zurich', null)).toBe(true)
    expect(matchesTripSearch(trip, 'client utrecht', null)).toBe(false)
  })

  it('lets every trip through while nothing is typed', () => {
    expect(matchesTripSearch(logEntry(), '', null)).toBe(true)
    expect(matchesTripSearch(logEntry(), '   ', null)).toBe(true)
  })
})
