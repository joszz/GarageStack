import { request } from '@/services/apiCore'

/** The optional parts the deployment has switched on, as far as the browser leaves something out without them. */
export interface Features {
  /** Looks the car's Dutch plate up at the RDW (RDW_ENABLED). */
  rdw: boolean
  /** Fetches the weather forecast (WEATHER_ENABLED). */
  weather: boolean
}

export const featuresApi = {
  get: () => request<Features>('/api/features'),
}
