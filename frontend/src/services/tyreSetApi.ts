import { request, requestJson } from '@/services/apiCore'

/** The tyres on a car, as the tyre season reminder goes by them. */
export type TyreSet = 'summer' | 'winter' | 'all-season'

export interface VehicleTyreSet {
  /** Null when nobody said which tyres are on. */
  fitted: TyreSet | null
  /** When the reminder's button said the set was fitted (ISO), or null. */
  fittedAt: string | null
  /** The maintenance item a swap is logged under, or null to log nothing. */
  logItemId: number | null
}

export const tyreSetApi = {
  get: (vin: string) => request<VehicleTyreSet>(`/api/vehicles/${vin}/tyre-set`),
  save: (vin: string, fitted: TyreSet | null, logItemId: number | null) =>
    requestJson<VehicleTyreSet>(`/api/vehicles/${vin}/tyre-set`, 'PUT', { fitted, logItemId }),
}
