import { defineStore } from 'pinia'
import { ref } from 'vue'
import { weatherApi } from '@/services/weatherApi'

/**
 * Whether the deployment fetches the weather forecast (WEATHER_ENABLED). The notification types
 * that need it are only offered once it says yes; the answer is the same for every car and every
 * visit, so it is asked once.
 */
export const useWeatherStore = defineStore('weather', () => {
  /** Null until the API has answered, or when it could not be asked. */
  const available = ref<boolean | null>(null)
  let request: Promise<void> | null = null

  function load(): Promise<void> {
    request ??= weatherApi
      .status()
      .then((status) => {
        available.value = status.enabled
      })
      .catch(() => {
        // Asked again next time: a failed request says nothing about the deployment.
        request = null
      })
    return request
  }

  return { available, load }
})
