/**
 * How strongly the phone vibrates. A browser lets a page choose how long a vibration lasts, not
 * how hard it is, so a stronger level is a longer pulse.
 */
export type HapticLevel = 'off' | 'light' | 'medium' | 'strong'

export const HAPTIC_LEVELS: readonly HapticLevel[] = ['off', 'light', 'medium', 'strong']

export const DEFAULT_HAPTIC_LEVEL: HapticLevel = 'light'

/**
 * What a vibration says. `tick`: something moved one step under the finger. `firm`: look, this
 * asks something. `done`: the car did it. `failed`: it did not, or never answered.
 */
export type HapticCue = 'tick' | 'firm' | 'done' | 'failed'

// Milliseconds. Below about 10 many phones do not move at all.
const PULSES: Record<Exclude<HapticLevel, 'off'>, { tick: number; firm: number; long: number }> = {
  light: { tick: 10, firm: 20, long: 120 },
  medium: { tick: 20, firm: 35, long: 180 },
  strong: { tick: 35, firm: 55, long: 250 },
}

// The still moment between the two pulses of `done`, long enough to count them.
const DONE_GAP_MS = 90

// Ticks that follow each other faster run together into one long buzz, so a fast drag skips some.
export const TICK_GAP_MS = 70

let level: HapticLevel = DEFAULT_HAPTIC_LEVEL
let lastTickAt = Number.NEGATIVE_INFINITY

/** Follows the device's setting (stores/settingsUi). */
export function setHapticLevel(next: HapticLevel) {
  level = next
}

/**
 * Whether the browser can vibrate. No browser on an iPhone can, and one on a computer says it can
 * without having anything to move.
 */
export function hapticsSupported(): boolean {
  return typeof navigator !== 'undefined' && typeof navigator.vibrate === 'function'
}

function patternOf(cue: HapticCue, pulses: (typeof PULSES)['light']): VibratePattern {
  switch (cue) {
    case 'tick':
      return pulses.tick
    case 'firm':
      return pulses.firm
    case 'done':
      return [pulses.firm, DONE_GAP_MS, pulses.firm]
    case 'failed':
      return pulses.long
  }
}

/**
 * Vibrates at the level chosen for this device; does nothing where that is off or not possible.
 * Chrome also drops it while the phone is silent or on do not disturb, and never tells the page.
 */
export function haptic(cue: HapticCue) {
  if (level === 'off' || !hapticsSupported()) return
  // Chrome refuses a vibration before the first tap on the page and logs it as an intervention.
  if (!navigator.userActivation?.hasBeenActive) return
  if (cue === 'tick') {
    const now = performance.now()
    if (now - lastTickAt < TICK_GAP_MS) return
    lastTickAt = now
  }
  navigator.vibrate(patternOf(cue, PULSES[level]))
}
