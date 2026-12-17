import { request, requestJson } from '@/services/apiCore'

/** How the last automatic lock went: locked, refused by the car, or no answer. */
export type AutoLockOutcome = 'locked' | 'failed' | 'noAnswer'

/** What told the Worker the driver had gone: the car's polls, or the phone. */
export type AutoLockTrigger = 'polls' | 'phone'

/** Walk-away locking as the user sets it. */
export interface AutoLockSettings {
  enabled: boolean
  /** How long after parking it waits at least, in minutes (0 to 60). */
  delayMinutes: number
  /** Also lock as soon as a phone seen at the car moves away from it. */
  usePhone: boolean
  /** How far that phone has to be from the car, in metres (50 to 1000). */
  phoneDistanceMeters: number
}

export interface AutoLock extends AutoLockSettings {
  lastRunAt: string | null
  lastOutcome: AutoLockOutcome | null
  lastTrigger: AutoLockTrigger | null
  /** The car's reason when the last lock failed, as it gave it. */
  lastDetail: string | null
}

/** The ranges the API takes (AutoLockLimits). */
export const AUTO_LOCK_LIMITS = {
  delayMinutes: { min: 0, max: 60, step: 1 },
  phoneDistanceMeters: { min: 50, max: 1000, step: 50 },
} as const

const url = (vin: string) => `/api/vehicles/${vin}/auto-lock`

export const autoLockApi = {
  get: (vin: string) => request<AutoLock>(url(vin)),
  save: (vin: string, body: AutoLockSettings) => requestJson<AutoLock>(url(vin), 'PUT', body),
}
