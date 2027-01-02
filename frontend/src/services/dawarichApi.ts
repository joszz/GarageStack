import { request, requestJson, send } from './apiCore'

export type DawarichState = 'ok' | 'badKey' | 'unreachable' | 'disabled'
export interface DawarichStatus {
  configured: boolean
  status: DawarichState
}
export interface LinkedPhoneTracker {
  trackerId: string
  createdAt: string
}
export interface PhoneTracker {
  trackerId: string
  lastSeenAt: string
}
export interface PhoneTrackers {
  linked: LinkedPhoneTracker[]
  available: PhoneTracker[]
  error: 'badKey' | 'unreachable' | null
}
/** Why phone GPS stands still: what the Worker ran into when it last asked Dawarich. */
export type PhoneGpsPauseReason = 'unreachable' | 'timeout' | 'serverError' | 'badKey'
export interface PhoneGpsStatus {
  /** Null while it works, and on a server that does not use it. */
  paused: { reason: PhoneGpsPauseReason; since: string } | null
  /** The finished trips, of every car, that wait for it. */
  waitingTrips: number
}

const path = (vin: string) => `/api/vehicles/${encodeURIComponent(vin)}/phone-trackers`
export const dawarichApi = {
  status: () => request<DawarichStatus>('/api/dawarich/status'),
  fusion: () => request<PhoneGpsStatus>('/api/dawarich/fusion'),
  trackers: (vin: string) => request<PhoneTrackers>(path(vin)),
  save: (vin: string, trackerIds: string[]) =>
    requestJson<LinkedPhoneTracker[]>(path(vin), 'PUT', { trackerIds }),
  backfill: (vin: string, from: string) => send(`${path(vin)}/backfill`, 'POST', { from }),
}
