import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { useVehicleStore } from '@/stores/vehicle'
import { vehicleApi, type Vehicle } from '@/services/vehicleApi'
import { useCarLoad } from '../useCarLoad'

const FIRST = 'FAKEVN00000000001'
const SECOND = 'FAKEVN00000000002'
const cars = (...vins: string[]) => vins.map((vin, i) => ({ id: i + 1, vin }) as Vehicle)

function mountWith(load: (vin: string) => unknown) {
  let reload!: () => Promise<void>
  mount({
    setup() {
      ;({ reload } = useCarLoad(load))
      return () => null
    },
  })
  return () => reload()
}

describe('useCarLoad', () => {
  const load = vi.fn<(vin: string) => Promise<void>>()

  beforeEach(() => {
    setActivePinia(createPinia())
    vi.restoreAllMocks()
    load.mockReset().mockResolvedValue()
  })

  it('loads once for the car that comes in, on the first page opened', async () => {
    vi.spyOn(vehicleApi, 'list').mockResolvedValue(cars(FIRST))

    mountWith(load)
    expect(load).not.toHaveBeenCalled()
    await flushPromises()

    expect(load.mock.calls).toEqual([[FIRST]])
  })

  it('loads at once for the car already there, without asking for the cars again', async () => {
    const list = vi.spyOn(vehicleApi, 'list')
    useVehicleStore().vehicles = cars(FIRST)

    mountWith(load)
    expect(load.mock.calls).toEqual([[FIRST]])
    await flushPromises()

    expect(load).toHaveBeenCalledTimes(1)
    expect(list).not.toHaveBeenCalled()
  })

  it('loads for a car that comes in after its own request for the cars failed', async () => {
    vi.spyOn(vehicleApi, 'list').mockRejectedValueOnce(new Error('offline'))
    mountWith(load)
    await flushPromises()
    expect(load).not.toHaveBeenCalled()

    useVehicleStore().vehicles = cars(FIRST)
    await flushPromises()

    expect(load.mock.calls).toEqual([[FIRST]])
  })

  it('reloads the same car once, and leaves another one to its own load', async () => {
    const store = useVehicleStore()
    store.vehicles = cars(FIRST)
    const reload = mountWith(load)
    await flushPromises()

    await reload()
    expect(load.mock.calls).toEqual([[FIRST], [FIRST]])

    // The list the server gives now has another car.
    vi.spyOn(store, 'fetchVehicles').mockImplementation(() => {
      store.vehicles = cars(SECOND)
      return Promise.resolve()
    })
    await reload()
    await flushPromises()

    expect(load.mock.calls).toEqual([[FIRST], [FIRST], [SECOND]])
  })
})
