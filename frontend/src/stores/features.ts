import { defineStore } from 'pinia'
import { ref } from 'vue'
import { featuresApi } from '@/services/featuresApi'

/**
 * Which optional parts this deployment has switched on. What needs one stays out of sight until
 * the answer is yes; the answer is the same for every car and every visit, so it is asked once.
 */
export const useFeaturesStore = defineStore('features', () => {
  // Null until the API has answered, or when it could not be asked.
  const rdw = ref<boolean | null>(null)
  const weather = ref<boolean | null>(null)
  let request: Promise<void> | null = null

  function load(): Promise<void> {
    request ??= featuresApi
      .get()
      .then((features) => {
        rdw.value = features.rdw
        weather.value = features.weather
      })
      .catch(() => {
        // Asked again next time: a failed request says nothing about the deployment.
        request = null
      })
    return request
  }

  return { rdw, weather, load }
})
