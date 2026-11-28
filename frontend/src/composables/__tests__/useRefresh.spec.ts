import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { nextTick, reactive, ref } from 'vue'
import { SPIN_TURN_MS } from '../useSpin'
import { useRefresh } from '../useRefresh'

const store = vi.hoisted(() => ({
  state: null as { activeVin: string | null; loading: boolean } | null,
}))
const command = vi.hoisted(() => ({
  send: vi.fn<(vin: string, command: string, mode: string) => void>(),
  sending: null as { value: string | null } | null,
}))
const connection = vi.hoisted(() => ({ reachable: true }))

vi.mock('@/stores/vehicle', () => ({ useVehicleStore: () => store.state }))
vi.mock('@/composables/useVehicleCommand', () => ({
  useVehicleCommand: () => ({ send: command.send, sending: command.sending }),
}))
vi.mock('@/composables/useConnection', () => ({ useConnection: () => connection }))

beforeEach(() => {
  store.state = reactive({ activeVin: 'FAKEVN00000000001', loading: false })
  command.sending = ref<string | null>(null)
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

  it('waits while a refresh runs, whether the store loads or the command is out', async () => {
    const { refreshing, disabled } = useRefresh()

    store.state!.loading = true
    await nextTick()
    expect(refreshing.value).toBe(true)
    expect(disabled.value).toBe(true)

    store.state!.loading = false
    command.sending!.value = 'refresh'
    await nextTick()
    expect(refreshing.value).toBe(true)
  })

  // The command is out in a moment: the icon turns from the press for a whole turn, and a second
  // press waits for it rather than sending the command again.
  it('turns from the press for a whole turn, however quick the command', async () => {
    vi.useFakeTimers()
    const { refresh, refreshing, disabled } = useRefresh()

    refresh()
    command.sending!.value = 'refresh'
    await nextTick()
    command.sending!.value = null
    await nextTick()
    expect(refreshing.value).toBe(true)
    expect(disabled.value).toBe(true)

    vi.advanceTimersByTime(SPIN_TURN_MS)
    expect(refreshing.value).toBe(false)
    expect(disabled.value).toBe(false)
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
