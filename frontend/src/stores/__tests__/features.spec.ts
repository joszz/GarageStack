import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { useFeaturesStore } from '@/stores/features'
import { featuresApi, type Features } from '@/services/featuresApi'

vi.mock('@/services/featuresApi', () => ({
  featuresApi: { get: vi.fn<() => Promise<Features>>() },
}))

describe('features store', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.mocked(featuresApi.get).mockReset()
  })

  it('learns what the deployment has switched on, asking once', async () => {
    vi.mocked(featuresApi.get).mockResolvedValue({ rdw: true, weather: false })
    const store = useFeaturesStore()

    await Promise.all([store.load(), store.load()])

    expect(store.rdw).toBe(true)
    expect(store.weather).toBe(false)
    expect(featuresApi.get).toHaveBeenCalledTimes(1)
  })

  it('asks again after a failed request, and decides nothing until then', async () => {
    vi.mocked(featuresApi.get)
      .mockRejectedValueOnce(new Error('offline'))
      .mockResolvedValueOnce({ rdw: false, weather: true })
    const store = useFeaturesStore()

    await store.load()
    expect(store.rdw).toBeNull()
    expect(store.weather).toBeNull()
    await store.load()

    expect(store.rdw).toBe(false)
    expect(store.weather).toBe(true)
  })
})
