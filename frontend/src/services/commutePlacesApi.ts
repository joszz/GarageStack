import { request, requestJson } from '@/services/apiCore'
import type { TripPurpose } from '@/services/tripLogApi'
import type { IsoWeekday } from '@/services/climateScheduleApi'

export type CommutePlaceKind = 'home' | 'work' | 'other'

export const COMMUTE_PLACE_KINDS: readonly CommutePlaceKind[] = ['home', 'work', 'other']

/** As the API's CommutePlaceLimits.LabelMaxLength. */
export const COMMUTE_PLACE_LABEL_MAX_LENGTH = 60

/** The radius a place may have, in metres, as the API checks it. */
export const COMMUTE_RADIUS = { min: 50, max: 1000, step: 50, default: 250 } as const

/** The charge level a plug-in reminder may go by, in %, as the API checks it. */
export const COMMUTE_PLUG_IN = { min: 10, max: 100, step: 10, default: 50 } as const

/**
 * Home, a work place or another place. Trips between home and work are labelled as commutes; a
 * trip that starts or ends at another place takes that place's purpose.
 */
export interface CommutePlace {
  id: number
  kind: CommutePlaceKind
  /** Optional for home and work; every other place has one. */
  label: string | null
  /** What trips to and from the place are for: set for another place, null for home and work. */
  purpose: TripPurpose | null
  latitude: number
  longitude: number
  radiusMeters: number
  /** Reaching or leaving the place sends a notification (place-arrival, place-departure). */
  notify: boolean
  /**
   * A car that plugs in, left here below this charge level (%) without the charger connected,
   * sends a reminder (not-plugged-in). Null leaves it off.
   */
  plugInBelowPercent: number | null
}

export type CommutePlaceInput = Omit<CommutePlace, 'id'>

/** The place as saved (null once removed), and how many trips it gave an automatic purpose and took it off. */
export interface CommutePlaceChange {
  place: CommutePlace | null
  marked: number
  cleared: number
}

/** When the car usually leaves a place on one weekday: time is HH:mm in the time zone asked for. */
export interface UsualDeparture {
  day: IsoWeekday
  time: string
}

/** The weekdays with a routine, learned from the last eight weeks of trips; Monday first. */
export interface UsualDepartures {
  days: UsualDeparture[]
}

const base = (vin: string) => `/api/vehicles/${vin}/commute-places`

export const commutePlacesApi = {
  list: (vin: string) => request<CommutePlace[]>(base(vin)),
  create: (vin: string, input: CommutePlaceInput) =>
    requestJson<CommutePlaceChange>(base(vin), 'POST', input),
  update: (vin: string, id: number, input: CommutePlaceInput) =>
    requestJson<CommutePlaceChange>(`${base(vin)}/${id}`, 'PUT', input),
  remove: (vin: string, id: number) =>
    requestJson<CommutePlaceChange>(`${base(vin)}/${id}`, 'DELETE'),
  departures: (vin: string, id: number, timeZoneId: string) =>
    request<UsualDepartures>(
      `${base(vin)}/${id}/departures?timeZoneId=${encodeURIComponent(timeZoneId)}`,
    ),
}
