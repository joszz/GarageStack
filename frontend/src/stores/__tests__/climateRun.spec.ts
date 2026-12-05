import { describe, it, expect, beforeEach, vi } from 'vitest'
import { setActivePinia, createPinia } from 'pinia'
import { useClimateRunStore } from '@/stores/climateRun'
import { useVehicleStore } from '@/stores/vehicle'
import { climateRunApi, type ClimateRun } from '@/services/climateRunApi'
import type { Vehicle } from '@/services/vehicleApi'

vi.mock('@/services/climateRunApi', () => ({
  climateRunApi: {
    get: vi.fn<() => Promise<ClimateRun | null>>(),
    start: vi.fn<() => Promise<ClimateRun>>(),
    extend: vi.fn<() => Promise<ClimateRun>>(),
    stop: vi.fn<() => Promise<void>>().mockResolvedValue(undefined),
  },
}))

const VIN = 'FAKEVN00000000001'

function run(overrides: Partial<ClimateRun> = {}): ClimateRun {
  return {
    mode: 'on',
    startedAt: '2026-11-29T06:00:00Z',
    until: '2026-11-29T06:30:00Z',
    active: true,
    restarts: 0,
    nextRestartAt: '2026-11-29T06:10:15Z',
    endedAt: null,
    endReason: null,
    endDetail: null,
    ...overrides,
  }
}

describe('useClimateRunStore', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
  })

  it('keeps the run the server started, and says it is going on', async () => {
    vi.mocked(climateRunApi.start).mockResolvedValue(run())
    const store = useClimateRunStore()

    expect(await store.start(VIN, 'on', 30)).toBe(true)

    expect(climateRunApi.start).toHaveBeenCalledWith(VIN, 'on', 30)
    expect(store.active?.until).toBe('2026-11-29T06:30:00Z')
  })

  it('answers false when the server refused the run', async () => {
    vi.mocked(climateRunApi.start).mockRejectedValue(new Error('refused'))
    const store = useClimateRunStore()

    expect(await store.start(VIN, 'on', 30)).toBe(false)
    expect(store.run).toBeNull()
  })

  it('shows no error for the car switched away from when its read fails last', async () => {
    let fail: (e: Error) => void = () => {}
    vi.mocked(climateRunApi.get).mockReturnValueOnce(new Promise((_, reject) => (fail = reject)))
    const vehicles = useVehicleStore()
    vehicles.vehicles = [
      { id: 7, vin: VIN } as Vehicle,
      { id: 8, vin: 'FAKEVN00000000002' } as Vehicle,
    ]
    const store = useClimateRunStore()

    const pending = store.fetchRun(VIN)
    vehicles.selectVehicle('FAKEVN00000000002')
    fail(new Error('timed out'))
    await pending

    expect(store.error).toBeNull()
  })

  it('counts an ended run as nothing going on, but keeps why it ended', async () => {
    vi.mocked(climateRunApi.get).mockResolvedValue(run({ active: false, endReason: 'driven' }))
    const store = useClimateRunStore()

    await store.fetchRun(VIN)

    expect(store.active).toBeNull()
    expect(store.run?.endReason).toBe('driven')
  })

  it("reads the run again when the server says the shown car's changed, and not for another car", async () => {
    vi.mocked(climateRunApi.get).mockResolvedValue(run({ restarts: 1 }))
    const vehicles = useVehicleStore()
    vehicles.vehicles = [{ id: 7, vin: VIN } as Vehicle]
    vehicles.selectVehicle(VIN)
    const store = useClimateRunStore()

    store.onChanged(8)
    expect(climateRunApi.get).not.toHaveBeenCalled()

    store.onChanged(7)
    await vi.waitFor(() => expect(store.run?.restarts).toBe(1))
    expect(climateRunApi.get).toHaveBeenCalledWith(VIN)
  })

  it('drops the run when another car is picked', async () => {
    vi.mocked(climateRunApi.get).mockResolvedValue(run())
    const vehicles = useVehicleStore()
    vehicles.vehicles = [
      { id: 7, vin: VIN } as Vehicle,
      { id: 8, vin: 'FAKEVN00000000002' } as Vehicle,
    ]
    vehicles.selectVehicle(VIN)
    const store = useClimateRunStore()
    await store.fetchRun(VIN)

    vehicles.selectVehicle('FAKEVN00000000002')
    await vi.waitFor(() => expect(store.run).toBeNull())
  })
})
