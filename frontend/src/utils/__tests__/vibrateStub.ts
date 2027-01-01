import { vi } from 'vitest'

/**
 * Gives the browser a phone's motor, on a page that was tapped before unless told otherwise, and
 * returns what it was asked to do. Not a spec itself, so importing it runs nothing. Undo it with
 * removeVibrate().
 */
export function stubVibrate({ tapped = true } = {}) {
  const vibrate = vi.fn<(pattern: VibratePattern) => boolean>().mockReturnValue(true)
  Object.defineProperty(navigator, 'vibrate', { value: vibrate, configurable: true })
  Object.defineProperty(navigator, 'userActivation', {
    value: { hasBeenActive: tapped, isActive: false },
    configurable: true,
  })
  return vibrate
}

export function removeVibrate(): void {
  Reflect.deleteProperty(navigator, 'vibrate')
  Reflect.deleteProperty(navigator, 'userActivation')
}
