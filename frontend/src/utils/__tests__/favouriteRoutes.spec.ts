import { describe, it, expect } from 'vitest'
import {
  endsOfPoints,
  featuredRoute,
  isRunOf,
  rangeCheck,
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

  it("reads a map trip's ends off its first and last fix", () => {
    const fix = (latitude: number, longitude: number) => ({ latitude, longitude })
    const ends = endsOfPoints([fix(52.3676, 4.9041), fix(52.2, 5.0), fix(52.0907, 5.1215)])

    expect(ends).toEqual({
      startLatitude: 52.3676,
      startLongitude: 4.9041,
      endLatitude: 52.0907,
      endLongitude: 5.1215,
    })
    expect(isRunOf(favouriteRoute(), ends!)).toBe(true)
    expect(endsOfPoints([])).toBeNull()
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
      notify: false,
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
      notify: false,
    })
  })

  it('checks a route against the battery on a car that plugs in, and the fuel on a hybrid', () => {
    const range = (electricRangeKm: number | null, fuelRangeKm: number | null) => ({
      electricRangeKm,
      fuelRangeKm,
    })
    // 40 km usually, so 48 km with the margin.
    expect(rangeCheck(40, 'bev', range(48, null))).toBe('covers')
    expect(rangeCheck(40, 'bev', range(47, null))).toBe('chargeFirst')
    expect(rangeCheck(40, 'phev', range(30, 500))).toBe('needsFuel')
    expect(rangeCheck(40, 'phev', range(60, 500))).toBe('covers')
    expect(rangeCheck(40, 'hev', range(null, 47))).toBe('refuelFirst')
    expect(rangeCheck(40, 'hev', range(null, 600))).toBe('covers')
  })

  it('says nothing about the range without a distance, a reading or a known drivetrain', () => {
    expect(rangeCheck(null, 'bev', { electricRangeKm: 300, fuelRangeKm: null })).toBeNull()
    expect(rangeCheck(40, 'bev', { electricRangeKm: null, fuelRangeKm: null })).toBeNull()
    expect(rangeCheck(40, 'bev', null)).toBeNull()
    expect(rangeCheck(40, 'unknown', { electricRangeKm: 300, fuelRangeKm: 600 })).toBeNull()
  })

  it('features the route driven most, the newest run settling a tie', () => {
    const a = favouriteRoute({
      id: 1,
      summary: runSummary({ runs: 3, lastRunAt: '2026-11-01T08:00:00Z' }),
    })
    const b = favouriteRoute({
      id: 2,
      summary: runSummary({ runs: 5, lastRunAt: '2026-10-01T08:00:00Z' }),
    })
    const c = favouriteRoute({
      id: 3,
      summary: runSummary({ runs: 5, lastRunAt: '2026-11-20T08:00:00Z' }),
    })

    expect(featuredRoute([a, b])?.id).toBe(2)
    expect(featuredRoute([a, b, c])?.id).toBe(3)
    expect(featuredRoute([])).toBeNull()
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
