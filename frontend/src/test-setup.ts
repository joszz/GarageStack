// Applied before every test file via vitest.config.ts setupFiles.
// Defines browser APIs that jsdom does not implement.
import { afterEach, vi } from 'vitest'
import { FakeIntersectionObserver } from './__tests__/fakeIntersectionObserver'

// The region comes from the machine's time zone, which differs between a laptop and CI, so every
// test runs in the Netherlands. region.spec imports the real detection to test it.
vi.mock('@/utils/region', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/utils/region')>()),
  detectRegion: () => 'NL',
}))

// Configurable, so a spec can stub it (vi.stubGlobal) whichever pool runs it.
Object.defineProperty(window, 'matchMedia', {
  writable: true,
  configurable: true,
  value: (query: string) => ({
    matches: false,
    media: query,
    onchange: null,
    addEventListener: () => {},
    removeEventListener: () => {},
    dispatchEvent: () => false,
  }),
})

// jsdom does not lay out or scroll. Configurable, so a spec can spy on it.
Object.defineProperty(HTMLElement.prototype, 'scrollIntoView', {
  writable: true,
  configurable: true,
  value: () => {},
})

// jsdom has no IntersectionObserver either: scrollToTheEnd in this fake's file moves a list on.
Object.defineProperty(window, 'IntersectionObserver', {
  writable: true,
  configurable: true,
  value: FakeIntersectionObserver,
})

// A changed setting is saved 300 ms later, through a store action, and calling an action makes that
// store's Pinia the active one again. Left waiting, the save could fire halfway through a slow next
// test and hand it this test's stores. Leaving the page saves at once, so every test ends with that,
// and with an empty storage: the next one starts without this one's settings.
afterEach(() => {
  window.dispatchEvent(new Event('pagehide'))
  localStorage.clear()
})
