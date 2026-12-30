import { buildQuery, request } from '@/services/apiCore'
import type { CommutePlaceKind } from '@/services/commutePlacesApi'
import type { Place } from '@/services/mapApi'

/** A place the car went to, with what its visits add up to. */
export interface VisitedPlace {
  /** The trip that last ended here, which names the place when its visits are asked for. */
  latestTripId: number
  latitude: number
  longitude: number
  /** The saved place this is, or null for a spot nobody saved. */
  saved: { id: number; kind: CommutePlaceKind; label: string | null } | null
  /** Null while no trip that ended here had its address looked up. */
  address: Place | null
  visits: number
  lastVisitAt: string
  /** The middle one of the stays known, or null when none is. */
  typicalStayMinutes: number | null
}

/** One visit: the trip that ended there. */
export interface PlaceVisit {
  tripId: number
  startedAt: string
  arrivedAt: string
  /** Null while the car is still there, or when nobody saw it come or go. */
  stayMinutes: number | null
  distanceKm: number
}

/** The trips that count: a period of them, or every one without a start. */
export interface VisitedPeriod {
  from?: string
  to?: string
}

const base = (vin: string) => `/api/vehicles/${vin}/visited-places`

export const visitedPlacesApi = {
  list: (vin: string, { from, to }: VisitedPeriod) =>
    request<VisitedPlace[]>(`${base(vin)}${buildQuery({ from, to })}`),
  visits: (vin: string, tripId: number, { from, to }: VisitedPeriod) =>
    request<PlaceVisit[]>(`${base(vin)}/${tripId}/visits${buildQuery({ from, to })}`),
}
