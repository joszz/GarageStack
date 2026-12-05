import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { effectScope, nextTick, ref } from 'vue'
import { useSpin } from '../useSpin'

const TURN = 1000

beforeEach(() => {
  vi.useFakeTimers()
})

afterEach(() => {
  vi.useRealTimers()
})

function spinOn(active: { value: boolean }) {
  const scope = effectScope()
  const spin = scope.run(() => useSpin(() => active.value, TURN))!
  return { ...spin, scope }
}

describe('useSpin', () => {
  // A refresh that is over in a moment still turns the icon once, rather than a flicker.
  it('turns a whole turn for work that ends at once', async () => {
    const active = ref(false)
    const { spinning, start } = spinOn(active)

    start()
    active.value = true
    await nextTick()
    active.value = false
    await nextTick()
    expect(spinning.value).toBe(true)

    vi.advanceTimersByTime(TURN - 1)
    expect(spinning.value).toBe(true)
    vi.advanceTimersByTime(1)
    expect(spinning.value).toBe(false)
  })

  // A press that sends nothing (the command is already out) still turns once, and then stops.
  it('stops after a turn when the press starts no work', () => {
    const { spinning, start } = spinOn(ref(false))

    start()
    vi.advanceTimersByTime(TURN)
    expect(spinning.value).toBe(false)
  })

  // Stopping halfway would snap the icon back: longer work stops at the next whole turn.
  it('keeps turning while the work runs, and stops at the whole turn after it ends', async () => {
    const active = ref(true)
    const { spinning } = spinOn(active)
    expect(spinning.value).toBe(true)

    vi.advanceTimersByTime(TURN * 2.5)
    expect(spinning.value).toBe(true)

    active.value = false
    await nextTick()
    vi.advanceTimersByTime(TURN / 2 - 1)
    expect(spinning.value).toBe(true)
    vi.advanceTimersByTime(1)
    expect(spinning.value).toBe(false)
  })

  it('leaves no timer behind once its scope ends', () => {
    const { start, scope } = spinOn(ref(false))

    start()
    scope.stop()
    expect(vi.getTimerCount()).toBe(0)
  })
})
