import { describe, it, expect } from 'vitest'
import {
  isRunOf,
  routeDraftFromTrip,
  routeInput,
  routeOfTrip,
  runEfficiency,
  summaryEfficiency,
} from '@/utils/favouriteRoutes'
import { logEntry, place } from '@/services/__tests__/tripLogFixtures'
import { favouriteRoute, runSummary } from '@/services/__tests__/favouriteRouteFixtures'
import type { CounterScale } from '@/utils/energy'

const fuel: CounterScale = { unit: 'litres', factor: 1 }
const kwh: CounterScale = { unit: 'kwh', factor: 1 }

// Amsterdam to Utrecht, and back.
const there = logEntry({
  startLatitude: 52.3676,
  startLongitude: 4.9041,
  endLatitude: 52.0907,
  endLongitude: 5.1215,
})
const back = logEntry({
  startLatitude: 52.0907,
  startLongitude: 5.1215,
  endLatitude: 52.3676,
  endLongitude: 4.9041,
})

describe('favourite routes', () => {
  it('counts a trip between the ends as a run, the way back only when the route counts both', () => {
    expect(isRunOf(favouriteRoute(), there)).toBe(true)
    expect(isRunOf(favouriteRoute(), back)).toBe(true)
    expect(isRunOf(favouriteRoute({ bothWays: false }), back)).toBe(false)
  })

  it('leaves out a trip that stops outside the radius', () => {
    // About 330 m north of the end.
    const near = { ...there, endLatitude: 52.0937 }
    expect(isRunOf(favouriteRoute({ radiusMeters: 250 }), near)).toBe(false)
    expect(isRunOf(favouriteRoute({ radiusMeters: 500 }), near)).toBe(true)
  })

  it('finds the first route a trip is a run of, or none', () => {
    const haarlem = favouriteRoute({ id: 2, endLatitude: 52.3871, endLongitude: 4.6458 })
    expect(routeOfTrip([haarlem, favouriteRoute()], there)?.id).toBe(1)
    expect(routeOfTrip([haarlem], there)).toBeNull()
  })

  it('drafts a route from a trip, named after its two towns when they differ', () => {
    const nameFor = (from: string, to: string) => `${from} to ${to}`
    const named = routeDraftFromTrip(
      { ...there, startPlace: place({ city: 'Amsterdam' }), endPlace: place({ city: 'Utrecht' }) },
      nameFor,
    )
    const sameTown = routeDraftFromTrip(
      { ...there, startPlace: place({ city: 'Utrecht' }), endPlace: place({ city: 'Utrecht' }) },
      nameFor,
    )

    expect(named).toEqual({
      name: 'Amsterdam to Utrecht',
      startLatitude: 52.3676,
      startLongitude: 4.9041,
      endLatitude: 52.0907,
      endLongitude: 5.1215,
      radiusMeters: 250,
      bothWays: true,
    })
    expect(sameTown.name).toBe('')
    expect(routeDraftFromTrip(there, nameFor).name).toBe('')
  })

  it('edits a saved route without its id or summary', () => {
    expect(routeInput(favouriteRoute())).toEqual({
      name: 'Home to Utrecht',
      startLatitude: 52.3676,
      startLongitude: 4.9041,
      endLatitude: 52.0907,
      endLongitude: 5.1215,
      radiusMeters: 250,
      bothWays: true,
    })
  })

  it("shows a plain hybrid's fuel per distance, and nothing off a plug-in car's counter", () => {
    const summary = runSummary({ counterUsed: 280, counterDistanceKm: 46.6 })
    const run = { ...there, distanceKm: 46.6, odometerStartKm: null, counterUsed: 280 }

    expect(summaryEfficiency(summary, fuel)).toEqual({
      quantity: 'fuelConsumption',
      metric: expect.closeTo(6.01, 2),
    })
    expect(runEfficiency(run, fuel)?.metric).toBeCloseTo(6.01, 2)
    expect(summaryEfficiency(summary, kwh)).toBeNull()
    expect(runEfficiency(run, kwh)).toBeNull()
    expect(summaryEfficiency(runSummary(), fuel)).toBeNull()
  })
})
