import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { nextTick, reactive } from 'vue'
import { SPIN_TURN_MS } from '../useSpin'
import { useRefresh } from '../useRefresh'

interface StoreState {
  activeVin: string | null
  refreshing: boolean
}
const store = vi.hoisted(() => ({ state: null as StoreState | null }))
const command = vi.hoisted(() => ({
  send: vi.fn<(vin: string, command: string, mode: string) => void>(),
}))
const connection = vi.hoisted(() => ({ reachable: true }))

vi.mock('@/stores/vehicle', () => ({ useVehicleStore: () => store.state }))
vi.mock('@/composables/useVehicleCommand', () => ({
  useVehicleCommand: () => ({ send: command.send }),
}))
vi.mock('@/composables/useConnection', () => ({ useConnection: () => connection }))

beforeEach(() => {
  store.state = reactive({ activeVin: 'FAKEVN00000000001', refreshing: false })
  command.send.mockClear()
  connection.reachable = true
})

afterEach(() => {
  vi.useRealTimers()
})

describe('useRefresh', () => {
  it('asks the chosen car for fresh data', () => {
    const { refresh, disabled } = useRefresh()

    expect(disabled.value).toBe(false)
    refresh()

    expect(command.send).toHaveBeenCalledWith('FAKEVN00000000001', 'refresh', 'force')
  })

  // Also one sent from another screen, as the store knows of them all.
  it('waits while a refresh runs', async () => {
    const { refreshing, disabled } = useRefresh()

    store.state!.refreshing = true
    await nextTick()
    expect(refreshing.value).toBe(true)
    expect(disabled.value).toBe(true)
  })

  // The command is out in a moment: the icon turns from the press for a whole turn, and a second
  // press waits for it rather than sending the command again.
  it('turns from the press for a whole turn, however quick the command', async () => {
    vi.useFakeTimers()
    const { refresh, refreshing, disabled } = useRefresh()

    refresh()
    store.state!.refreshing = true
    await nextTick()
    store.state!.refreshing = false
    await nextTick()
    expect(refreshing.value).toBe(true)
    expect(disabled.value).toBe(true)

    vi.advanceTimersByTime(SPIN_TURN_MS)
    expect(refreshing.value).toBe(false)
    expect(disabled.value).toBe(false)
  })

  // The request returns at once, the car answers up to ~30s later: the icon turns until then.
  it('keeps turning until the gateway answers the refresh', async () => {
    vi.useFakeTimers()
    const { refresh, refreshing, disabled } = useRefresh()

    refresh()
    store.state!.refreshing = true
    await nextTick()
    vi.advanceTimersByTime(SPIN_TURN_MS * 5)
    expect(refreshing.value).toBe(true)
    expect(disabled.value).toBe(true)

    store.state!.refreshing = false
    await nextTick()
    vi.advanceTimersByTime(SPIN_TURN_MS)
    expect(refreshing.value).toBe(false)
  })

  it('sends nothing before a car is chosen', () => {
    store.state!.activeVin = null
    const { refresh, disabled } = useRefresh()

    expect(disabled.value).toBe(true)
    refresh()
    expect(command.send).not.toHaveBeenCalled()
  })

  it('is not offered without the server', () => {
    connection.reachable = false
    expect(useRefresh().canRefresh.value).toBe(false)
  })
})
