import type { FavouriteRoute, RouteRunSummary } from '@/services/favouriteRoutesApi'

export function runSummary(overrides: Partial<RouteRunSummary> = {}): RouteRunSummary {
  return {
    runs: 3,
    typicalSeconds: 29 * 60,
    fastestSeconds: 27 * 60,
    slowestSeconds: 45 * 60,
    fastestTripId: 1,
    slowestTripId: 3,
    typicalDistanceKm: 46.6,
    counterUsed: null,
    counterDistanceKm: null,
    lastRunAt: '2026-11-23T17:00:00Z',
    ...overrides,
  }
}

/** Home in Amsterdam to Utrecht, both ways. */
export function favouriteRoute(overrides: Partial<FavouriteRoute> = {}): FavouriteRoute {
  return {
    id: 1,
    name: 'Home to Utrecht',
    startLatitude: 52.3676,
    startLongitude: 4.9041,
    endLatitude: 52.0907,
    endLongitude: 5.1215,
    radiusMeters: 250,
    bothWays: true,
    notify: false,
    summary: runSummary(),
    ...overrides,
  }
}
