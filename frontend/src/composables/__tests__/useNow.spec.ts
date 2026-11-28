import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { effectScope } from 'vue'
import { useNow } from '../useNow'

beforeEach(() => {
  vi.useFakeTimers()
  vi.setSystemTime(new Date('2026-11-28T12:00:00Z'))
})

afterEach(() => {
  vi.useRealTimers()
})

describe('useNow', () => {
  it('moves on every interval, and stops with its scope', () => {
    const scope = effectScope()
    const now = scope.run(() => useNow(60_000))!
    const start = now.value

    vi.advanceTimersByTime(60_000)
    expect(now.value).toBe(start + 60_000)

    scope.stop()
    expect(vi.getTimerCount()).toBe(0)
  })
})
