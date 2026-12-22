import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { useWeatherStore } from '@/stores/weather'
import { weatherApi, type WeatherStatus } from '@/services/weatherApi'

vi.mock('@/services/weatherApi', () => ({
  weatherApi: { status: vi.fn<() => Promise<WeatherStatus>>() },
}))

describe('weather store', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.mocked(weatherApi.status).mockReset()
  })

  it('learns whether the forecast is on, asking once', async () => {
    vi.mocked(weatherApi.status).mockResolvedValue({ enabled: true })
    const store = useWeatherStore()

    await Promise.all([store.load(), store.load()])

    expect(store.available).toBe(true)
    expect(weatherApi.status).toHaveBeenCalledTimes(1)
  })

  it('asks again after a failed request', async () => {
    vi.mocked(weatherApi.status)
      .mockRejectedValueOnce(new Error('offline'))
      .mockResolvedValueOnce({ enabled: false })
    const store = useWeatherStore()

    await store.load()
    expect(store.available).toBeNull()
    await store.load()

    expect(store.available).toBe(false)
  })
})
