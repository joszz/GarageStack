import { computed, onScopeDispose, shallowRef } from 'vue'

// How long a first tap waits for the second before it lapses.
export const CONFIRM_WINDOW_MS = 4000

// Longer for a press that came from a keyboard or a screen reader, which first has to read out what
// the button now asks. Moving on from the button disarms it sooner.
export const CONFIRM_WINDOW_KEYBOARD_MS = 20_000

// The one button waiting for its second tap, anywhere in the app. Arming another disarms it, so
// two can never wait at once: a phone moves no focus on a tap, so a blur alone would not catch it.
const armedOwner = shallowRef<symbol | null>(null)
let timer: ReturnType<typeof setTimeout> | undefined

/**
 * A two-tap confirmation for something hard to undo: the first tap arms the caller (its button
 * then asks), a second tap within a few seconds goes ahead. Waiting, or arming any other caller,
 * disarms. ConfirmButton is the one caller; a page uses that.
 */
export function useTwoTapConfirm(windowMs = CONFIRM_WINDOW_MS) {
  const owner = Symbol('two-tap-confirm')
  const armed = computed(() => armedOwner.value === owner)

  function disarm() {
    if (!armed.value) return
    clearTimeout(timer)
    armedOwner.value = null
  }

  /** True when this tap confirms; false when it only armed, for `waitMs`. */
  function tap(waitMs = windowMs): boolean {
    if (armed.value) {
      disarm()
      return true
    }
    clearTimeout(timer)
    armedOwner.value = owner
    timer = setTimeout(disarm, waitMs)
    return false
  }

  onScopeDispose(disarm)

  return { armed, tap, disarm }
}
