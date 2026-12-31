import { describe, it, expect, beforeEach, vi } from 'vitest'
import { nextTick } from 'vue'
import { setActivePinia, createPinia } from 'pinia'
import { useRdwStore } from '@/stores/rdw'
import { ApiError } from '@/services/apiCore'
import { featuresApi, type Features } from '@/services/featuresApi'
import type { RdwStatus } from '@/services/rdwApi'
import type { Vehicle } from '@/services/vehicleApi'
import { useVehicleStore } from '@/stores/vehicle'

vi.mock('@/services/featuresApi', () => ({
  featuresApi: { get: vi.fn<() => Promise<Features>>() },
}))

vi.mock('@/services/rdwApi', () => ({
  rdwApi: {
    get: vi.fn<() => Promise<RdwStatus>>(),
    setLicensePlate: vi.fn<() => Promise<RdwStatus>>(),
  },
}))

const withPlate: RdwStatus = { licensePlate: 'AB123C', info: null }

describe('useRdwStore', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
    vi.mocked(featuresApi.get).mockResolvedValue({ rdw: true, weather: true })
  })

  it('reads the plate where the deployment looks plates up', async () => {
    const { rdwApi } = await import('@/services/rdwApi')
    vi.mocked(rdwApi.get).mockResolvedValue(withPlate)
    const store = useRdwStore()

    await store.fetchStatus('VIN1')

    expect(store.available).toBe(true)
    expect(store.hasPlate).toBe(true)
  })

  it('never asks for a plate while lookups are switched off', async () => {
    const { rdwApi } = await import('@/services/rdwApi')
    vi.mocked(featuresApi.get).mockResolvedValue({ rdw: false, weather: true })
    const store = useRdwStore()

    await store.fetchStatus('VIN1')
    await store.fetchStatus('VIN1')

    expect(store.available).toBe(false)
    expect(store.hasPlate).toBe(false)
    expect(store.error).toBeNull()
    expect(rdwApi.get).not.toHaveBeenCalled()
  })

  it('asks again later when it could not learn what is switched on', async () => {
    const { rdwApi } = await import('@/services/rdwApi')
    vi.mocked(featuresApi.get).mockRejectedValueOnce(new Error('offline'))
    vi.mocked(rdwApi.get).mockResolvedValue(withPlate)
    const store = useRdwStore()

    await store.ensureLoaded('VIN1')
    expect(store.available).toBeNull()
    await store.ensureLoaded('VIN1')

    expect(store.hasPlate).toBe(true)
  })

  it('keeps a failure as an error', async () => {
    const { rdwApi } = await import('@/services/rdwApi')
    vi.mocked(rdwApi.get).mockRejectedValue(new ApiError(500, '/api/vehicles/VIN1/rdw'))
    const store = useRdwStore()

    await store.fetchStatus('VIN1')

    expect(store.error).not.toBeNull()
  })

  it('has no plate to show while the feature is on but no plate is set', async () => {
    const { rdwApi } = await import('@/services/rdwApi')
    vi.mocked(rdwApi.get).mockResolvedValue({ licensePlate: null, info: null })
    const store = useRdwStore()

    await store.fetchStatus('VIN1')

    expect(store.available).toBe(true)
    expect(store.hasPlate).toBe(false)
  })

  it('sends a blank plate as none, and takes the answer as the new status', async () => {
    const { rdwApi } = await import('@/services/rdwApi')
    vi.mocked(rdwApi.setLicensePlate).mockResolvedValue({ licensePlate: null, info: null })
    const store = useRdwStore()

    await store.setLicensePlate('VIN1', '   ')

    expect(rdwApi.setLicensePlate).toHaveBeenCalledWith('VIN1', null)
    expect(store.status).toEqual({ licensePlate: null, info: null })
  })

  it('asks once for two callers at the same moment', async () => {
    const { rdwApi } = await import('@/services/rdwApi')
    vi.mocked(rdwApi.get).mockResolvedValue(withPlate)
    const store = useRdwStore()

    await Promise.all([store.ensureLoaded('VIN1'), store.ensureLoaded('VIN1')])
    await store.ensureLoaded('VIN1')

    expect(rdwApi.get).toHaveBeenCalledTimes(1)
  })

  it("reads the other car's plate after a switch, without showing the first one meanwhile", async () => {
    const { rdwApi } = await import('@/services/rdwApi')
    const otherPlate: RdwStatus = { licensePlate: 'XY987Z', info: null }
    vi.mocked(rdwApi.get).mockImplementation(async (vin: string) =>
      vin === 'VIN1' ? withPlate : otherPlate,
    )
    const store = useRdwStore()

    await store.ensureLoaded('VIN1')
    await store.ensureLoaded('VIN1')
    expect(rdwApi.get).toHaveBeenCalledTimes(1)

    const switching = store.ensureLoaded('VIN2')
    expect(store.status).toBeNull()
    await switching
    expect(store.status?.licensePlate).toBe('XY987Z')
    expect(rdwApi.get).toHaveBeenCalledTimes(2)
  })
})

describe('useRdwStore with more than one car', () => {
  const A = 'FAKEVN00000000001'
  const B = 'FAKEVN00000000002'
  const plateA: RdwStatus = { licensePlate: 'AB123C', info: null }
  const plateB: RdwStatus = { licensePlate: 'XY987Z', info: null }

  /** An answer, or a failure, that arrives only when the test says so. */
  function deferred<T>() {
    let resolve!: (value: T) => void
    let reject!: (e: Error) => void
    const promise = new Promise<T>((res, rej) => {
      resolve = res
      reject = rej
    })
    return { promise, resolve, reject }
  }

  beforeEach(() => {
    localStorage.clear()
    setActivePinia(createPinia())
    // Reset, not clear: a queued answer left by one case must not reach the next.
    vi.resetAllMocks()
    vi.mocked(featuresApi.get).mockResolvedValue({ rdw: true, weather: true })
    useVehicleStore().vehicles = [{ id: 1, vin: A } as Vehicle, { id: 2, vin: B } as Vehicle]
  })

  it("reads the new car's plate when the previous car's lookup is still running", async () => {
    const { rdwApi } = await import('@/services/rdwApi')
    const slow = deferred<RdwStatus>()
    vi.mocked(rdwApi.get).mockReturnValueOnce(slow.promise).mockResolvedValueOnce(plateB)
    const store = useRdwStore()

    const first = store.ensureLoaded(A)
    useVehicleStore().selectVehicle(B)
    await nextTick()
    await store.ensureLoaded(B)
    slow.resolve(plateA)
    await first

    expect(rdwApi.get).toHaveBeenLastCalledWith(B)
    expect(store.status).toEqual(plateB)
    expect(store.available).toBe(true)
  })

  it("drops the previous car's plate on a switch", async () => {
    const { rdwApi } = await import('@/services/rdwApi')
    vi.mocked(rdwApi.get).mockResolvedValueOnce(plateA)
    const store = useRdwStore()
    await store.fetchStatus(A)

    useVehicleStore().selectVehicle(B)
    await nextTick()

    expect(store.status).toBeNull()
  })

  it('shows no error for the car switched away from when its lookup fails last', async () => {
    const { rdwApi } = await import('@/services/rdwApi')
    const slow = deferred<RdwStatus>()
    vi.mocked(rdwApi.get).mockReturnValueOnce(slow.promise)
    const store = useRdwStore()

    const pending = store.fetchStatus(A)
    useVehicleStore().selectVehicle(B)
    slow.reject(new ApiError(500, '/api/vehicles/' + A + '/rdw'))
    await pending

    expect(store.error).toBeNull()
  })

  it('keeps no plate saved for the car switched away from', async () => {
    const { rdwApi } = await import('@/services/rdwApi')
    const slow = deferred<RdwStatus>()
    vi.mocked(rdwApi.setLicensePlate).mockReturnValueOnce(slow.promise)
    const store = useRdwStore()

    const saving = store.setLicensePlate(A, 'AB123C')
    useVehicleStore().selectVehicle(B)
    slow.resolve(plateA)
    await saving

    expect(store.status).toBeNull()
  })
})
