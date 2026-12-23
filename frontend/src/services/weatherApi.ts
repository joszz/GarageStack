import { request } from '@/services/apiCore'
import { browserTimeZone } from '@/utils/dates'

/** Whether the deployment fetches the weather forecast for where the car is parked. */
export interface WeatherStatus {
  enabled: boolean
}

/** One local day of the forecast where the car last was. */
export interface WeatherDay {
  /** "YYYY-MM-DD". */
  date: string
  minTemperatureC: number
  maxTemperatureC: number
  precipitationMm: number
  /** The highest chance of rain or snow in any hour, 0 to 100. */
  precipitationProbability: number | null
}

export const weatherApi = {
  status: () => request<WeatherStatus>('/api/weather'),
  /** The coming week, empty while the forecast is off or could not be had. */
  week: (vin: string) =>
    request<WeatherDay[]>(
      `/api/vehicles/${vin}/weather?timeZone=${encodeURIComponent(browserTimeZone())}`,
    ),
}
