import { request, requestJson } from '@/services/apiCore'
import { COMMUTE_RADIUS } from '@/services/commutePlacesApi'
import type { TripLogEntry } from '@/services/tripLogApi'

/** As the API's FavouriteRouteLimits.NameMaxLength. */
export const FAVOURITE_ROUTE_NAME_MAX_LENGTH = 60

/** How near either end a run has to start and stop, in metres: the same bounds as home and work. */
export const FAVOURITE_ROUTE_RADIUS = COMMUTE_RADIUS

/**
 * What a route's runs add up to. Typical is the median. Every figure is null without runs; the
 * counter is the car's day counter over the runs that report it, in its own unit (utils/energy).
 */
export interface RouteRunSummary {
  runs: number
  typicalSeconds: number | null
  fastestSeconds: number | null
  slowestSeconds: number | null
  fastestTripId: number | null
  slowestTripId: number | null
  typicalDistanceKm: number | null
  counterUsed: number | null
  counterDistanceKm: number | null
  lastRunAt: string | null
}

/** A drive made again and again, saved by its two ends; every trip between them is a run of it. */
export interface FavouriteRoute {
  id: number
  name: string
  startLatitude: number
  startLongitude: number
  endLatitude: number
  endLongitude: number
  radiusMeters: number
  /** The way back counts as a run too. */
  bothWays: boolean
  /** A run of it sends a notification once saved, with its time against the usual. */
  notify: boolean
  summary: RouteRunSummary
}

export type FavouriteRouteInput = Omit<FavouriteRoute, 'id' | 'summary'>

/** A route with every run of it, oldest first. */
export interface FavouriteRouteRuns {
  route: FavouriteRoute
  runs: TripLogEntry[]
}

const base = (vin: string) => `/api/vehicles/${vin}/favourite-routes`

export const favouriteRoutesApi = {
  list: (vin: string) => request<FavouriteRoute[]>(base(vin)),
  runs: (vin: string, id: number) => request<FavouriteRouteRuns>(`${base(vin)}/${id}/runs`),
  create: (vin: string, input: FavouriteRouteInput) =>
    requestJson<FavouriteRoute>(base(vin), 'POST', input),
  update: (vin: string, id: number, input: FavouriteRouteInput) =>
    requestJson<FavouriteRoute>(`${base(vin)}/${id}`, 'PUT', input),
  remove: (vin: string, id: number) => requestJson<void>(`${base(vin)}/${id}`, 'DELETE'),
}
