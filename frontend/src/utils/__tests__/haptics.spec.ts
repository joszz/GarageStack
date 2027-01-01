import { afterAll, afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import {
  DEFAULT_HAPTIC_LEVEL,
  haptic,
  hapticsSupported,
  setHapticLevel,
  TICK_GAP_MS,
  type HapticCue,
  type HapticLevel,
} from '../haptics'
import { removeVibrate, stubVibrate } from './vibrateStub'

/** How long the phone moves in all, leaving out the still moments between the pulses. */
function moving(pattern: VibratePattern): number {
  return [pattern].flat().reduce((sum, ms, index) => (index % 2 === 0 ? sum + ms : sum), 0)
}

// One clock for all of them, as a new one starts at zero again: before the last tick.
beforeAll(() => vi.useFakeTimers())
afterAll(() => vi.useRealTimers())

beforeEach(() => {
  // Clear of a tick the test before this one played.
  vi.advanceTimersByTime(TICK_GAP_MS)
})

afterEach(() => {
  setHapticLevel(DEFAULT_HAPTIC_LEVEL)
  removeVibrate()
})

describe('haptic', () => {
  it.each<HapticCue>(['tick', 'firm', 'done', 'failed'])(
    'lasts longer at every stronger level (%s)',
    (cue) => {
      const vibrate = stubVibrate()
      for (const level of ['light', 'medium', 'strong'] as HapticLevel[]) {
        setHapticLevel(level)
        haptic(cue)
        vi.advanceTimersByTime(TICK_GAP_MS)
      }

      const [light, medium, strong] = vibrate.mock.calls.map(([pattern]) => moving(pattern))
      expect(light).toBeGreaterThan(0)
      expect(medium).toBeGreaterThan(light!)
      expect(strong).toBeGreaterThan(medium!)
    },
  )

  // Told apart without looking: two pulses against a single long one.
  it('says done with two pulses and failed with one, longer than any other', () => {
    const vibrate = stubVibrate()
    for (const cue of ['tick', 'firm', 'done', 'failed'] as HapticCue[]) haptic(cue)

    const [tick, firm, done, failed] = vibrate.mock.calls.map(([pattern]) => pattern)
    expect(done).toHaveLength(3)
    expect(moving(failed!)).toBeGreaterThan(moving(done!))
    expect(moving(firm!)).toBeGreaterThan(moving(tick!))
  })

  it('does nothing when it is off', () => {
    const vibrate = stubVibrate()
    setHapticLevel('off')

    haptic('tick')
    haptic('failed')

    expect(vibrate).not.toHaveBeenCalled()
  })

  it('stays still before the first tap, which Chrome would refuse and log', () => {
    const vibrate = stubVibrate({ tapped: false })

    haptic('done')

    expect(vibrate).not.toHaveBeenCalled()
  })

  it('leaves out ticks that would run together, and no other cue', () => {
    const vibrate = stubVibrate()

    haptic('tick')
    vi.advanceTimersByTime(TICK_GAP_MS - 1)
    haptic('tick')
    expect(vibrate).toHaveBeenCalledOnce()

    haptic('firm')
    expect(vibrate).toHaveBeenCalledTimes(2)

    vi.advanceTimersByTime(1)
    haptic('tick')
    expect(vibrate).toHaveBeenCalledTimes(3)
  })

  it('knows a browser that cannot vibrate, and does nothing there', () => {
    expect(hapticsSupported()).toBe(false)
    expect(() => haptic('done')).not.toThrow()

    stubVibrate()
    expect(hapticsSupported()).toBe(true)
  })
})
