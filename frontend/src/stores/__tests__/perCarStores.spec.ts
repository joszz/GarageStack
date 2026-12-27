import { describe, it, expect, beforeEach, vi } from 'vitest'
import { nextTick } from 'vue'
import { createPinia, setActivePinia } from 'pinia'
import { useVehicleStore } from '@/stores/vehicle'
import { useMaintenanceStore } from '@/stores/maintenance'
import { useClimateSchedulesStore } from '@/stores/climateSchedules'
import { useCommutePlacesStore } from '@/stores/commutePlaces'
import { useDriversStore } from '@/stores/drivers'
import { useFavouriteRoutesStore } from '@/stores/favouriteRoutes'
import { useRemindersStore } from '@/stores/reminders'
import { maintenanceApi, type MaintenanceItem } from '@/services/maintenanceApi'
import { climateScheduleApi, type ClimateSchedule } from '@/services/climateScheduleApi'
import { commutePlacesApi, type CommutePlace } from '@/services/commutePlacesApi'
import { driversApi, type VehicleDrivers } from '@/services/driversApi'
import { reminderApi, type Reminder } from '@/services/reminderApi'
import { favouriteRoutesApi, type FavouriteRoute } from '@/services/favouriteRoutesApi'
import type { Vehicle } from '@/services/vehicleApi'

vi.mock('@/services/maintenanceApi', () => ({
  maintenanceApi: { list: vi.fn<(vin: string) => Promise<MaintenanceItem[]>>() },
}))
vi.mock('@/services/climateScheduleApi', () => ({
  climateScheduleApi: { list: vi.fn<(vin: string) => Promise<ClimateSchedule[]>>() },
}))
vi.mock('@/services/commutePlacesApi', () => ({
  commutePlacesApi: { list: vi.fn<(vin: string) => Promise<CommutePlace[]>>() },
}))
vi.mock('@/services/driversApi', () => ({
  driversApi: { list: vi.fn<(vin: string) => Promise<VehicleDrivers>>() },
}))
vi.mock('@/services/reminderApi', () => ({
  reminderApi: { list: vi.fn<(vin: string) => Promise<Reminder[]>>() },
}))
vi.mock('@/services/favouriteRoutesApi', () => ({
  favouriteRoutesApi: { list: vi.fn<(vin: string) => Promise<FavouriteRoute[]>>() },
}))

const A = 'FAKEVN00000000001'
const B = 'FAKEVN00000000002'

function car(id: number, vin: string): Vehicle {
  return {
    id,
    vin,
    name: null,
    model: `Car ${id}`,
    series: null,
    createdAt: '2026-01-01T00:00:00Z',
    vehicleType: 'bev',
    vehicleTypeOverride: null,
    hvBatteryCapacityKwh: null,
    supportsTargetSoc: false,
    hasPowerTailgate: false,
    seatHeatingMaxLevel: 3,
    hasSteeringWheelHeating: true,
    hasSunroof: false,
    canHeatBatteryNow: true,
  }
}

/** A list answer, or a failure, that arrives only when the test says so. */
function deferred<T>() {
  let resolve!: (value: T) => void
  let reject!: (e: Error) => void
  const promise = new Promise<T>((res, rej) => {
    resolve = res
    reject = rej
  })
  return { promise, resolve, reject }
}

type Row = { id: number }
const plainList = (rows: Row[]) => rows

// Each of these stores holds a list for the active car; `answer` is how its API sends one.
const cases = [
  {
    name: 'maintenance',
    list: () => vi.mocked(maintenanceApi.list),
    store: () => useMaintenanceStore(),
    fetch: (vin: string) => useMaintenanceStore().fetchItems(vin),
    read: () => useMaintenanceStore().items,
    error: () => useMaintenanceStore().itemsError,
    answer: plainList,
  },
  {
    name: 'reminders',
    list: () => vi.mocked(reminderApi.list),
    store: () => useRemindersStore(),
    fetch: (vin: string) => useRemindersStore().fetchReminders(vin),
    read: () => useRemindersStore().reminders,
    error: () => useRemindersStore().loadError,
    answer: plainList,
  },
  {
    name: 'climate schedules',
    list: () => vi.mocked(climateScheduleApi.list),
    store: () => useClimateSchedulesStore(),
    fetch: (vin: string) => useClimateSchedulesStore().fetchSchedules(vin),
    read: () => useClimateSchedulesStore().schedules,
    error: () => useClimateSchedulesStore().itemsError,
    answer: plainList,
  },
  {
    name: 'commute places',
    list: () => vi.mocked(commutePlacesApi.list),
    store: () => useCommutePlacesStore(),
    fetch: (vin: string) => useCommutePlacesStore().fetchPlaces(vin),
    read: () => useCommutePlacesStore().places,
    error: () => useCommutePlacesStore().loadError,
    answer: plainList,
  },
  {
    name: 'drivers',
    list: () => vi.mocked(driversApi.list),
    store: () => useDriversStore(),
    fetch: (vin: string) => useDriversStore().fetchDrivers(vin),
    read: () => useDriversStore().drivers,
    error: () => useDriversStore().loadError,
    answer: (rows: Row[]) => ({ drivers: rows, phones: [] }),
  },
  {
    name: 'favourite routes',
    list: () => vi.mocked(favouriteRoutesApi.list),
    store: () => useFavouriteRoutesStore(),
    fetch: (vin: string) => useFavouriteRoutesStore().fetchRoutes(vin),
    read: () => useFavouriteRoutesStore().routes,
    error: () => useFavouriteRoutesStore().loadError,
    answer: plainList,
  },
] as const

describe.each(cases)('the $name store with more than one car', (c) => {
  beforeEach(() => {
    localStorage.clear()
    setActivePinia(createPinia())
    vi.clearAllMocks()
    useVehicleStore().vehicles = [car(1, A), car(2, B)]
    c.store()
  })

  it("drops the previous car's list when another car is picked", async () => {
    c.list().mockResolvedValueOnce(c.answer([{ id: 1 }]) as never)
    await c.fetch(A)
    expect(c.read()).toHaveLength(1)

    useVehicleStore().selectVehicle(B)
    await nextTick()

    expect(c.read()).toEqual([])
  })

  it('ignores an answer for the car switched away from', async () => {
    const slow = deferred<never>()
    c.list().mockReturnValueOnce(slow.promise)
    const pending = c.fetch(A)

    useVehicleStore().selectVehicle(B)
    await nextTick()
    slow.resolve(c.answer([{ id: 1 }]) as never)
    await pending

    expect(c.read()).toEqual([])
  })

  it('shows no error for the car switched away from when its request fails last', async () => {
    const slow = deferred<never>()
    c.list().mockReturnValueOnce(slow.promise)
    const pending = c.fetch(A)

    useVehicleStore().selectVehicle(B)
    await nextTick()
    slow.reject(new Error('timed out'))
    await pending

    expect(c.error()).toBeNull()
  })

  it("keeps the active car's answer", async () => {
    c.list().mockResolvedValueOnce(c.answer([{ id: 7 }]) as never)
    await c.fetch(A)

    expect(c.read()).toEqual([{ id: 7 }])
  })
})
