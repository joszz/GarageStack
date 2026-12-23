import { request, requestJson, send } from '@/services/apiCore'

/** Where a live trip link is in its one drive. */
export type LiveTripState = 'waiting' | 'driving' | 'ended'

/** A live trip link as its owner sees it, without its token. */
export interface LiveTripLink {
  id: number
  createdAt: string
  expiresAt: string
  /** A link whose drive ended is not listed. */
  state: Exclude<LiveTripState, 'ended'>
}

export interface CreatedLiveTripLink {
  link: LiveTripLink
  /** For the link's address, given this once. */
  token: string
}

export interface LiveTripPosition {
  latitude: number
  longitude: number
  speedKmh: number | null
  heading: number | null
  recordedAt: string
}

/** What a live trip link's page shows. */
export interface LiveTrip {
  state: LiveTripState
  expiresAt: string
  position: LiveTripPosition | null
  /** The drive's route since the link was made, oldest first. */
  trail: { latitude: number; longitude: number }[]
}

/** The longest a link stays open, in hours, as the API allows. */
export const LIVE_TRIP_MAX_HOURS = 12

/** The header the token travels in, so it stays out of every address and log. */
const TOKEN_HEADER = 'X-Live-Token'

export const liveTripApi = {
  list: (vin: string) => request<LiveTripLink[]>(`/api/vehicles/${vin}/live-links`),
  create: (vin: string, hours: number) =>
    requestJson<CreatedLiveTripLink>(`/api/vehicles/${vin}/live-links`, 'POST', { hours }),
  stop: (vin: string, id: number) => send(`/api/vehicles/${vin}/live-links/${id}`, 'DELETE'),
  /** What the link shows, without signing in. */
  read: (token: string) => request<LiveTrip>('/api/live', { headers: { [TOKEN_HEADER]: token } }),
}

/**
 * The address to send: the token goes after the #, which the browser never sends to a server, so
 * it is in no access log on the way. The page reads it from there and sends it in a header.
 */
export function liveTripUrl(token: string, origin = window.location.origin): string {
  return `${origin}${import.meta.env.BASE_URL}live#${token}`
}
