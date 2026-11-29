import { describe, it, expect, beforeEach, vi } from 'vitest'
import { effectScope, nextTick } from 'vue'
import { setActivePinia, createPinia } from 'pinia'
import { useVehicleNotificationTidy } from '@/composables/useVehicleNotificationTidy'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { useVehicleStore } from '@/stores/vehicle'
import type { UsePushOptions } from '@/composables/usePush'
import type { Vehicle } from '@/services/vehicleApi'

const resync = vi.hoisted(() => vi.fn<(options: UsePushOptions) => Promise<void>>())

vi.mock('@/composables/usePush', () => ({ resyncPushSubscription: resync }))

const car = (id: number) => ({ id, vin: `FAKEVN0000000000${id}` }) as Vehicle

function setUp(vehicles: Vehicle[], byVehicle: Record<string, string[]>) {
  const settings = useUiSettingsStore()
  const vehicleStore = useVehicleStore()
  vehicleStore.vehicles = vehicles
  settings.notificationTypeExclusions = ['low-tyre']
  settings.notificationTypeExclusionsByVehicle = byVehicle
  effectScope().run(() => useVehicleNotificationTidy())
  return { settings, vehicleStore }
}

describe('useVehicleNotificationTidy', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    localStorage.clear()
    resync.mockReset().mockResolvedValue(undefined)
  })

  it('leaves the per-car lists of an account that still has both cars', () => {
    const { settings } = setUp([car(1), car(2)], { '1': ['doors-open-parked'] })

    expect(settings.notificationTypeExclusionsByVehicle).toEqual({ '1': ['doors-open-parked'] })
    expect(resync).not.toHaveBeenCalled()
  })

  it("folds the last car's list into the device's once the other car leaves, and tells the server", async () => {
    const { settings, vehicleStore } = setUp([car(1), car(2)], { '1': ['doors-open-parked'] })

    vehicleStore.vehicles = [car(1)]
    await nextTick()

    expect(settings.notificationTypeExclusions).toEqual(['low-tyre', 'doors-open-parked'])
    expect(settings.notificationTypeExclusionsByVehicle).toEqual({})
    const options = resync.mock.calls[0]![0]
    expect(options.excludedCategories?.()).toEqual(['low-tyre', 'doors-open-parked'])
    expect(options.excludedCategoriesByVehicle?.()).toEqual({})
  })

  it('tidies on opening, for a car that left while the app was closed', () => {
    const { settings } = setUp([car(1)], { '1': ['engine-start'], '2': ['low-fuel'] })

    expect(settings.notificationTypeExclusions).toEqual(['low-tyre', 'engine-start'])
    expect(settings.notificationTypeExclusionsByVehicle).toEqual({})
    expect(resync).toHaveBeenCalledOnce()
  })

  it('waits for the cars before changing anything', () => {
    const { settings } = setUp([], { '1': ['engine-start'] })

    expect(settings.notificationTypeExclusionsByVehicle).toEqual({ '1': ['engine-start'] })
    expect(resync).not.toHaveBeenCalled()
  })
})
