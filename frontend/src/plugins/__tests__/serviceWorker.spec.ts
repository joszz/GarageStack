import { beforeEach, describe, expect, it, vi } from 'vitest'
import { watchServiceWorkerUpdates } from '@/plugins/serviceWorker'

// A stand-in ServiceWorkerContainer: an event target whose controller the test swaps, the way
// the browser does when a worker claims the page.
class FakeContainer extends EventTarget {
  controller: object | null
  registration = Object.assign(new EventTarget(), {
    installing: null as EventTarget | null,
    unregister: vi.fn<() => Promise<boolean>>().mockResolvedValue(true),
  })
  constructor(controller: object | null) {
    super()
    this.controller = controller
  }
  getRegistration() {
    return Promise.resolve(this.registration)
  }
  takeControl(worker: object) {
    this.controller = worker
    this.dispatchEvent(new Event('controllerchange'))
  }
}

let reload: ReturnType<typeof vi.fn<() => void>>

function installContainer(controller: object | null) {
  const container = new FakeContainer(controller)
  Object.defineProperty(navigator, 'serviceWorker', { configurable: true, value: container })
  return container
}

beforeEach(() => {
  reload = vi.fn<() => void>()
})

describe('watchServiceWorkerUpdates', () => {
  it('does not reload when the first worker claims an uncontrolled page', () => {
    // A first visit: the worker that just installed serves the build the page already runs.
    const container = installContainer(null)
    watchServiceWorkerUpdates(reload)

    container.takeControl({ id: 'first' })

    expect(reload).not.toHaveBeenCalled()
  })

  it('reloads when a new worker replaces the one in control', () => {
    const container = installContainer({ id: 'old' })
    watchServiceWorkerUpdates(reload)

    container.takeControl({ id: 'new' })

    expect(reload).toHaveBeenCalledTimes(1)
  })

  it('reloads for an update that arrives after the first claim in the same visit', () => {
    const container = installContainer(null)
    watchServiceWorkerUpdates(reload)

    container.takeControl({ id: 'first' })
    container.takeControl({ id: 'update' })

    expect(reload).toHaveBeenCalledTimes(1)
  })

  it('reloads only once when control changes again while reloading', () => {
    const container = installContainer({ id: 'old' })
    watchServiceWorkerUpdates(reload)

    container.takeControl({ id: 'new' })
    container.takeControl({ id: 'newer' })

    expect(reload).toHaveBeenCalledTimes(1)
  })

  // Lost signal while an update downloads: the worker in control still has the app and its saved
  // data, so throwing it away would leave nothing to show offline.
  it('keeps the worker in control when an update fails to install', async () => {
    const container = installContainer({ id: 'old' })
    watchServiceWorkerUpdates(reload)
    window.dispatchEvent(new Event('load'))
    await Promise.resolve()

    const update = Object.assign(new EventTarget(), { state: 'installing' })
    container.registration.installing = update
    container.registration.dispatchEvent(new Event('updatefound'))
    update.state = 'redundant'
    update.dispatchEvent(new Event('statechange'))
    await Promise.resolve()

    expect(container.registration.unregister).not.toHaveBeenCalled()
    expect(reload).not.toHaveBeenCalled()
  })
})
