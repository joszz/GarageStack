import { beforeEach, describe, expect, it, vi } from 'vitest'
import { effectScope, nextTick } from 'vue'
import { createPinia, setActivePinia } from 'pinia'
import { usePushAfterSignIn } from '@/composables/usePushAfterSignIn'
import type { UsePushOptions } from '@/composables/usePush'
import { useAuthStore } from '@/stores/auth'
import { useVehicleStore } from '@/stores/vehicle'
import type { Vehicle } from '@/services/vehicleApi'

const restore = vi.hoisted(() => vi.fn<(options: UsePushOptions) => Promise<void>>())

vi.mock('@/composables/usePush', () => ({ restorePushSubscription: restore }))

const inAnHour = () => new Date(Date.now() + 3_600_000).toISOString()

describe('usePushAfterSignIn', () => {
  beforeEach(() => {
    localStorage.clear()
    setActivePinia(createPinia())
    restore.mockReset().mockResolvedValue(undefined)
  })

  it('waits for the car, as its settings come in with it', async () => {
    const auth = useAuthStore()
    auth.username = 'demo'
    auth.expiresAtUtc = inAnHour()
    effectScope().run(() => usePushAfterSignIn())
    expect(restore).not.toHaveBeenCalled()

    useVehicleStore().vehicles = [{ id: 1, vin: 'FAKEVN00000000001' } as Vehicle]
    await nextTick()

    expect(restore).toHaveBeenCalledOnce()
  })

  // The car's data stays in its store across a sign-out, so the car itself never changes.
  it('starts them again after signing out and in on the same page', async () => {
    useVehicleStore().vehicles = [{ id: 1, vin: 'FAKEVN00000000001' } as Vehicle]
    const auth = useAuthStore()
    effectScope().run(() => usePushAfterSignIn())
    expect(restore).not.toHaveBeenCalled()

    auth.username = 'demo'
    auth.expiresAtUtc = inAnHour()
    await nextTick()

    expect(restore).toHaveBeenCalledOnce()
  })
})
