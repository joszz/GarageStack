import { request, requestJson, send } from '@/services/apiCore'
import type { ClimateOnMode } from '@/utils/climate'

/** Why a climate run ended. */
export type ClimateRunEnd =
  'finished' | 'stopped' | 'switchedOff' | 'driven' | 'restartFailed' | 'restartUnanswered'

/** Climate kept on past the car's own 10 minutes: the server starts it again as each runs out. */
export interface ClimateRun {
  mode: ClimateOnMode
  startedAt: string
  /** When it ends, or ended at the latest. */
  until: string
  active: boolean
  /** How many times climate was started again. */
  restarts: number
  /** When climate is started again next, or null when the run ends first or is over. */
  nextRestartAt: string | null
  endedAt: string | null
  endReason: ClimateRunEnd | null
  /** The car's reason when it refused to start climate again. */
  endDetail: string | null
}

const base = (vin: string) => `/api/vehicles/${vin}/climate-run`

export const climateRunApi = {
  /** The car's run, going on or the last one; null when it never had one. */
  get: async (vin: string) => (await request<ClimateRun | undefined>(base(vin))) ?? null,
  start: (vin: string, mode: ClimateOnMode, minutes: number) =>
    requestJson<ClimateRun>(base(vin), 'PUT', { mode, minutes }),
  extend: (vin: string) => requestJson<ClimateRun>(`${base(vin)}/extend`, 'POST'),
  stop: (vin: string) => send(base(vin), 'DELETE'),
}
