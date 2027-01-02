import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { driversApi, type VehicleDriverChange, type VehicleDrivers } from '@/services/driversApi'
import { useDriversStore } from '@/stores/drivers'

vi.mock('@/services/driversApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/services/driversApi')>()),
  driversApi: {
    list: vi.fn<() => Promise<VehicleDrivers>>(),
    create: vi.fn<() => Promise<VehicleDriverChange>>(),
    update: vi.fn<() => Promise<VehicleDriverChange>>(),
    remove: vi.fn<() => Promise<VehicleDriverChange>>(),
  },
}))

const api = vi.mocked(driversApi)
const sam = { id: 1, name: 'Sam', trackerIds: ['app:one'] }
const kim = { id: 2, name: 'Kim', trackerIds: [] }
const list: VehicleDrivers = {
  drivers: [sam, kim],
  phones: [{ trackerId: 'app:one', lastSeenAt: null }],
}
const input = { name: 'Kim', trackerIds: [] }

describe('useDriversStore', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.resetAllMocks()
    api.list.mockResolvedValue(list)
  })

  it('reads the drivers with the phones they can be known by', async () => {
    const store = useDriversStore()

    await store.fetchDrivers('VIN1')

    expect(store.drivers).toEqual([sam, kim])
    expect(store.phones).toEqual(list.phones)
    expect(store.loading).toBe(false)
  })

  it('keeps why the drivers could not be read', async () => {
    api.list.mockRejectedValue(new Error('down'))
    const store = useDriversStore()

    await store.fetchDrivers('VIN1')

    expect(store.loadError?.message).toBe('down')
  })

  // The trip log page reloads on the revision: a saved driver may have labelled trips again.
  it('adds a driver, reads the list again and counts the change', async () => {
    api.create.mockResolvedValue({ driver: kim, relabelled: 4 })
    const store = useDriversStore()

    expect(await store.saveDriver('VIN1', input)).toEqual({ driver: kim, relabelled: 4 })

    expect(api.create).toHaveBeenCalledWith('VIN1', input)
    expect(store.drivers).toEqual([sam, kim])
    expect(store.revision).toBe(1)
  })

  it('replaces the driver with the id given', async () => {
    api.update.mockResolvedValue({ driver: kim, relabelled: 0 })
    const store = useDriversStore()

    await store.saveDriver('VIN1', input, 2)

    expect(api.update).toHaveBeenCalledWith('VIN1', 2, input)
    expect(api.create).not.toHaveBeenCalled()
  })

  it('removes a driver', async () => {
    api.remove.mockResolvedValue({ driver: null, relabelled: 7 })
    api.list.mockResolvedValue({ ...list, drivers: [sam] })
    const store = useDriversStore()

    expect(await store.removeDriver('VIN1', 2)).toEqual({ driver: null, relabelled: 7 })
    expect(store.drivers).toEqual([sam])
    expect(store.revision).toBe(1)
  })

  it('answers null and keeps the reason when a change is refused', async () => {
    api.create.mockRejectedValue(new Error('refused'))
    api.remove.mockRejectedValue(new Error('gone'))
    const store = useDriversStore()

    expect(await store.saveDriver('VIN1', input)).toBeNull()
    expect(store.actionError?.message).toBe('refused')
    expect(await store.removeDriver('VIN1', 2)).toBeNull()
    expect(store.actionError?.message).toBe('gone')
    expect(store.revision).toBe(0)
  })
})
