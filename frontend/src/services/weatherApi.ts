import { request } from '@/services/apiCore'

/** Whether the deployment fetches the weather forecast for where the car is parked. */
export interface WeatherStatus {
  enabled: boolean
}

export const weatherApi = {
  status: () => request<WeatherStatus>('/api/weather'),
}
