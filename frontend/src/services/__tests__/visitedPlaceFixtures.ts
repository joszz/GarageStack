import type { VisitedPlace } from '../visitedPlacesApi'

/** A garage in Utrecht nobody saved, visited three times; override what a test is about. */
export function visitedPlace(over: Partial<VisitedPlace> = {}): VisitedPlace {
  return {
    latestTripId: 1,
    latitude: 52.0907,
    longitude: 5.1215,
    saved: null,
    address: {
      displayName: null,
      road: 'Dorpsstraat',
      houseNumber: '1',
      city: 'Utrecht',
      postcode: null,
      countryCode: 'nl',
    },
    visits: 3,
    lastVisitAt: '2026-10-05T09:00:00Z',
    typicalStayMinutes: 90,
    ...over,
  }
}
