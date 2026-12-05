import type { TripLogEntry } from '@/services/tripLogApi'
import {
  FAVOURITE_ROUTE_NAME_MAX_LENGTH,
  FAVOURITE_ROUTE_RADIUS,
  type FavouriteRoute,
  type FavouriteRouteInput,
  type RouteRunSummary,
} from '@/services/favouriteRoutesApi'
import { efficiency, scaledCounter, type CounterScale, type Efficiency } from '@/utils/energy'
import { distanceKm } from '@/utils/geo'
import { cityName } from '@/utils/places'
import { tripCounterOverDistance } from '@/utils/tripLog'

type RouteEnds = Pick<
  FavouriteRoute,
  'startLatitude' | 'startLongitude' | 'endLatitude' | 'endLongitude' | 'radiusMeters' | 'bothWays'
>

function within(
  centre: [number, number],
  radiusMeters: number,
  latitude: number,
  longitude: number,
): boolean {
  return distanceKm(centre, [latitude, longitude]) * 1000 <= radiusMeters
}

/**
 * Whether a trip is a run of the route: it starts near one end and stops near the other, or the
 * other way round when the route counts both ways. The API's FavouriteRouteRule decides the same,
 * so a trip the trip log names a run is one the routes page lists.
 */
export function isRunOf(route: RouteEnds, trip: TripLogEntry): boolean {
  const start: [number, number] = [route.startLatitude, route.startLongitude]
  const end: [number, number] = [route.endLatitude, route.endLongitude]
  const r = route.radiusMeters
  const fromStartToEnd =
    within(start, r, trip.startLatitude, trip.startLongitude) &&
    within(end, r, trip.endLatitude, trip.endLongitude)
  const fromEndToStart =
    route.bothWays &&
    within(end, r, trip.startLatitude, trip.startLongitude) &&
    within(start, r, trip.endLatitude, trip.endLongitude)
  return fromStartToEnd || fromEndToStart
}

/** The first of the routes the trip is a run of, or null when it is a run of none. */
export function routeOfTrip<R extends RouteEnds>(
  routes: readonly R[],
  trip: TripLogEntry,
): R | null {
  return routes.find((route) => isRunOf(route, trip)) ?? null
}

/**
 * A new route from a trip's two ends, counting both ways at the usual radius. Its name is the two
 * towns, when the trip log looked them up and they differ; the driver names it otherwise.
 */
export function routeDraftFromTrip(
  trip: TripLogEntry,
  nameFor: (from: string, to: string) => string,
): FavouriteRouteInput {
  const from = cityName(trip.startPlace)
  const to = cityName(trip.endPlace)
  const name =
    from && to && from !== to ? nameFor(from, to).slice(0, FAVOURITE_ROUTE_NAME_MAX_LENGTH) : ''
  return {
    name,
    startLatitude: trip.startLatitude,
    startLongitude: trip.startLongitude,
    endLatitude: trip.endLatitude,
    endLongitude: trip.endLongitude,
    radiusMeters: FAVOURITE_ROUTE_RADIUS.default,
    bothWays: true,
  }
}

// The counter over a distance as an efficiency. Only a plain hybrid's fuel counter, as the trip
// log shows a trip's use: a plug-in car's day counter can jump by tens of kWh while parked (issue
// #551), which the statistics catch per day against the since-charge counter, but a single trip
// has nothing to check it against.
function scaledEfficiency(
  counter: number | null,
  distanceKm: number | null,
  scale: CounterScale,
): Efficiency | null {
  if (scale.unit !== 'litres') return null
  const scaled = scaledCounter(counter, scale)
  if (scaled === null || distanceKm === null) return null
  return efficiency({ counter: scaled, distanceKm }, scale.unit)
}

/** A saved route as the form edits it: everything but its id and what its runs add up to. */
export function routeInput(route: FavouriteRoute): FavouriteRouteInput {
  return {
    name: route.name,
    startLatitude: route.startLatitude,
    startLongitude: route.startLongitude,
    endLatitude: route.endLatitude,
    endLongitude: route.endLongitude,
    radiusMeters: route.radiusMeters,
    bothWays: route.bothWays,
  }
}

/** What the runs used per distance, over the runs that report the car's counter. */
export function summaryEfficiency(
  summary: RouteRunSummary,
  scale: CounterScale,
): Efficiency | null {
  return scaledEfficiency(summary.counterUsed, summary.counterDistanceKm, scale)
}

/** What one run used per distance; null without counter readings or over too short a run. */
export function runEfficiency(run: TripLogEntry, scale: CounterScale): Efficiency | null {
  const used = tripCounterOverDistance(run)
  return used ? scaledEfficiency(used.counter, used.distanceKm, scale) : null
}
