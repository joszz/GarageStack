import { describe, it, expect, beforeEach, vi } from 'vitest'
import { setActivePinia, createPinia } from 'pinia'
import { useFavouriteRoutesStore } from '@/stores/favouriteRoutes'
import { useVehicleStore } from '@/stores/vehicle'
import { favouriteRoutesApi } from '@/services/favouriteRoutesApi'
import { favouriteRoute } from '@/services/__tests__/favouriteRouteFixtures'
import { logEntry } from '@/services/__tests__/tripLogFixtures'
import { routeInput } from '@/utils/favouriteRoutes'

vi.mock('@/services/favouriteRoutesApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/services/favouriteRoutesApi')>()
  return {
    ...actual,
    favouriteRoutesApi: {
      list: vi.fn<typeof actual.favouriteRoutesApi.list>(),
      runs: vi.fn<typeof actual.favouriteRoutesApi.runs>(),
      create: vi.fn<typeof actual.favouriteRoutesApi.create>(),
      update: vi.fn<typeof actual.favouriteRoutesApi.update>(),
      remove: vi.fn<typeof actual.favouriteRoutesApi.remove>(),
    },
  }
})

const api = vi.mocked(favouriteRoutesApi)
const utrecht = favouriteRoute()
const haarlem = favouriteRoute({ id: 2, name: 'Home to Haarlem' })

describe('useFavouriteRoutesStore', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
  })

  it('lists the routes, and says so once it has, so none is told from not yet', async () => {
    api.list.mockResolvedValue([utrecht, haarlem])
    const store = useFavouriteRoutesStore()
    expect(store.loaded).toBe(false)

    await store.fetchRoutes('VIN1')

    expect(store.routes).toEqual([utrecht, haarlem])
    expect(store.loaded).toBe(true)
  })

  it('adds a saved route, and replaces a changed one in its place', async () => {
    api.list.mockResolvedValue([utrecht])
    api.create.mockResolvedValue(haarlem)
    api.update.mockResolvedValue({ ...utrecht, name: 'To the office' })
    const store = useFavouriteRoutesStore()
    await store.fetchRoutes('VIN1')

    const added = await store.saveRoute('VIN1', routeInput(haarlem))
    await store.saveRoute('VIN1', { ...routeInput(utrecht), name: 'To the office' }, 1)

    expect(added).toEqual(haarlem)
    expect(api.update).toHaveBeenCalledWith(
      'VIN1',
      1,
      expect.objectContaining({ name: 'To the office' }),
    )
    expect(store.routes.map((r) => r.name)).toEqual(['To the office', 'Home to Haarlem'])
  })

  it('keeps the reason when a save is refused', async () => {
    api.create.mockRejectedValue(new Error('refused'))
    const store = useFavouriteRoutesStore()

    expect(await store.saveRoute('VIN1', routeInput(utrecht))).toBeNull()
    expect(store.actionError?.message).toBe('refused')
  })

  it("keeps a route's runs, and forgets them once the route changes or goes", async () => {
    api.list.mockResolvedValue([utrecht])
    api.runs.mockResolvedValue({ route: utrecht, runs: [logEntry()] })
    api.update.mockResolvedValue(utrecht)
    api.remove.mockResolvedValue(undefined)
    const store = useFavouriteRoutesStore()
    await store.fetchRoutes('VIN1')

    await store.fetchRuns('VIN1', 1)
    expect(store.runs.get(1)?.runs).toHaveLength(1)
    await store.saveRoute('VIN1', routeInput(utrecht), 1)
    expect(store.runs.has(1)).toBe(false)

    await store.fetchRuns('VIN1', 1)
    expect(await store.removeRoute('VIN1', 1)).toBe(true)
    expect(store.routes).toEqual([])
    expect(store.runs.has(1)).toBe(false)
  })

  it('drops the routes when another car is picked', async () => {
    api.list.mockResolvedValue([utrecht])
    const store = useFavouriteRoutesStore()
    await store.fetchRoutes('VIN1')

    useVehicleStore().switchCount++
    await Promise.resolve()

    expect(store.routes).toEqual([])
    expect(store.loaded).toBe(false)
  })
})
