import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'

import { createHandlerBoundToURL } from 'workbox-precaching'
import { NavigationRoute, registerRoute } from 'workbox-routing'

vi.mock('workbox-precaching', () => ({
  cleanupOutdatedCaches: vi.fn<() => void>(),
  precacheAndRoute: vi.fn<() => void>(),
  createHandlerBoundToURL: vi.fn<(url: string) => () => Promise<Response>>(
    () => () => Promise.resolve(new Response('app shell')),
  ),
}))

// The real NavigationRoute keeps its lists private; this one shows what the worker passed.
vi.mock('workbox-routing', () => ({
  registerRoute: vi.fn<(route: unknown) => void>(),
  NavigationRoute: class {
    constructor(
      readonly handler: unknown,
      readonly options: { allowlist?: RegExp[]; denylist?: RegExp[] },
    ) {}
  },
}))

// Strategies and plugins as plain records of what the worker configured them with.
vi.mock('workbox-strategies', () => ({
  StaleWhileRevalidate: class {
    readonly kind = 'stale-while-revalidate'
    constructor(readonly options: unknown) {}
  },
  NetworkFirst: class {
    readonly kind = 'network-first'
    constructor(readonly options: unknown) {}
  },
  CacheFirst: class {
    readonly kind = 'cache-first'
    constructor(readonly options: unknown) {}
  },
}))

vi.mock('workbox-expiration', () => ({
  ExpirationPlugin: class {
    constructor(readonly options: Record<string, unknown>) {}
  },
}))

type Listener = (event: unknown) => void

interface FakeClient {
  url: string
  postMessage: ReturnType<typeof vi.fn<(message: unknown) => void>>
  focus: ReturnType<typeof vi.fn<() => void>>
  navigate: ReturnType<typeof vi.fn<(url: string) => Promise<null>>>
}

const ORIGIN = 'https://garage.example'

// The parts of ServiceWorkerGlobalScope sw.ts touches, recording what it does with them.
function fakeWorkerScope(clients: FakeClient[] = []) {
  const listeners = new Map<string, Listener>()
  return {
    listeners,
    __WB_MANIFEST: [],
    location: { origin: ORIGIN },
    addEventListener: (type: string, listener: Listener) => listeners.set(type, listener),
    skipWaiting: vi.fn<() => Promise<void>>(),
    registration: {
      showNotification: vi
        .fn<(title: string, options: NotificationOptions) => Promise<void>>()
        .mockResolvedValue(),
      navigationPreload: { disable: vi.fn<() => Promise<void>>().mockResolvedValue() },
    },
    navigator: {
      setAppBadge: vi.fn<(count?: number) => Promise<void>>().mockResolvedValue(),
      clearAppBadge: vi.fn<() => Promise<void>>().mockResolvedValue(),
    },
    clients: {
      matchAll: vi.fn<() => Promise<FakeClient[]>>().mockResolvedValue(clients),
      openWindow: vi.fn<(url: string) => Promise<null>>().mockResolvedValue(null),
      claim: vi.fn<() => Promise<void>>().mockResolvedValue(),
    },
  }
}

function client(url = `${ORIGIN}/map`): FakeClient {
  return {
    url,
    postMessage: vi.fn<(message: unknown) => void>(),
    focus: vi.fn<() => void>(),
    navigate: vi.fn<(url: string) => Promise<null>>().mockResolvedValue(null),
  }
}

// Fires an event at the worker's listener and waits for what it handed to waitUntil.
async function dispatch(scope: ReturnType<typeof fakeWorkerScope>, type: string, event: object) {
  let pending: Promise<unknown> = Promise.resolve()
  scope.listeners.get(type)!({ ...event, waitUntil: (p: Promise<unknown>) => (pending = p) })
  await pending
}

function pushEvent(body: unknown) {
  const text = typeof body === 'string' ? body : JSON.stringify(body)
  return { data: { text: () => text, json: () => JSON.parse(text) } }
}

async function loadWorker(clients: FakeClient[] = []) {
  const scope = fakeWorkerScope(clients)
  vi.stubGlobal('self', scope)
  vi.resetModules()
  await import('../sw')
  return scope
}

describe('service worker', () => {
  beforeEach(() => {
    vi.resetModules()
    vi.mocked(registerRoute).mockClear()
    vi.mocked(createHandlerBoundToURL).mockClear()
  })

  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('shows a pushed notification, sets the badge and tells the open windows', async () => {
    const window = client()
    const scope = await loadWorker([window])

    await dispatch(
      scope,
      'push',
      pushEvent({
        title: 'Door left open',
        body: 'Front left',
        url: '/?card=doors',
        category: 'doors-open-parked',
        unreadCount: 3,
      }),
    )

    expect(scope.registration.showNotification).toHaveBeenCalledWith(
      'Door left open',
      expect.objectContaining({
        body: 'Front left',
        tag: 'doors-open-parked',
        data: { url: '/?card=doors' },
      }),
    )
    expect(scope.navigator.setAppBadge).toHaveBeenCalledWith(3)
    expect(window.postMessage).toHaveBeenCalledWith({
      type: 'NOTIFICATION_RECEIVED',
      category: 'doors-open-parked',
    })
  })

  it('shows a plain-text push under the app name', async () => {
    const scope = await loadWorker()

    await dispatch(scope, 'push', pushEvent('Charging complete'))

    expect(scope.registration.showNotification).toHaveBeenCalledWith(
      'GarageStack',
      expect.objectContaining({ body: 'Charging complete', data: { url: '/' } }),
    )
  })

  it('ignores a push without a payload', async () => {
    const scope = await loadWorker()

    scope.listeners.get('push')!({
      data: null,
      waitUntil: vi.fn<(promise: Promise<unknown>) => void>(),
    })

    expect(scope.registration.showNotification).not.toHaveBeenCalled()
  })

  it('opens the notification in an open window, clearing the badge', async () => {
    const window = client()
    const scope = await loadWorker([window])
    const notification = { close: vi.fn<() => void>(), data: { url: '/statistics' } }

    await dispatch(scope, 'notificationclick', { notification })

    expect(notification.close).toHaveBeenCalled()
    expect(scope.navigator.clearAppBadge).toHaveBeenCalled()
    expect(window.focus).toHaveBeenCalled()
    expect(window.navigate).toHaveBeenCalledWith(`${ORIGIN}/statistics`)
  })

  it('opens a new window when none is open', async () => {
    const scope = await loadWorker()

    await dispatch(scope, 'notificationclick', {
      notification: { close: vi.fn<() => void>(), data: { url: '/map' } },
    })

    expect(scope.clients.openWindow).toHaveBeenCalledWith(`${ORIGIN}/map`)
  })

  // A push payload names where a click goes; it may only ever be a page of GarageStack itself.
  it('never sends a click to another site', async () => {
    const scope = await loadWorker()

    await dispatch(scope, 'notificationclick', {
      notification: { close: vi.fn<() => void>(), data: { url: 'https://evil.example/phish' } },
    })

    expect(scope.clients.openWindow).toHaveBeenCalledWith('/')
  })

  describe('buttons on a notification', () => {
    const VIN = 'FAKEVN00000000001'
    const lock = { name: 'lock', title: 'Lock', sent: 'Lock sent to the car.' }
    const done = { name: 'maintenance-done', title: 'Mark as done', sent: 'Logged as done today.' }

    function shown(scope: ReturnType<typeof fakeWorkerScope>, call = 0) {
      return scope.registration.showNotification.mock.calls[call] as unknown as [
        string,
        NotificationOptions & { actions?: unknown; data: Record<string, unknown> },
      ]
    }

    function clickEvent(action: string, data: Record<string, unknown>) {
      return {
        action,
        notification: {
          close: vi.fn<() => void>(),
          title: 'Car left unlocked',
          tag: 'unlocked-parked',
          data: { url: '/', vin: VIN, ...data },
        },
      }
    }

    function stubFetch(...responses: Response[]) {
      const fetch = vi.fn<(input: string, init?: RequestInit) => Promise<Response>>()
      for (const response of responses) fetch.mockResolvedValueOnce(response)
      vi.stubGlobal('fetch', fetch)
      return fetch
    }

    it('shows the buttons the push names, and keeps what they act on', async () => {
      const scope = await loadWorker()

      await dispatch(
        scope,
        'push',
        pushEvent({
          title: 'Car left unlocked',
          body: 'Parked and unlocked',
          category: 'unlocked-parked',
          vin: VIN,
          actions: [lock],
        }),
      )

      const [, options] = shown(scope)
      expect(options.actions).toEqual([{ action: 'lock', title: 'Lock' }])
      expect(options.data).toEqual({
        url: '/',
        vin: VIN,
        maintenanceItemId: undefined,
        category: 'unlocked-parked',
        actions: [lock],
      })
    })

    it('shows no buttons, and keeps no car, for a push without actions', async () => {
      const scope = await loadWorker()

      await dispatch(scope, 'push', pushEvent({ title: 'Charged', vin: VIN }))

      const [, options] = shown(scope)
      expect(options.actions).toBeUndefined()
      expect(options.data).toEqual({ url: '/' })
    })

    it('locks the car without opening the app, and says so', async () => {
      const fetch = stubFetch(new Response(null, { status: 202 }))
      const scope = await loadWorker()

      await dispatch(scope, 'notificationclick', clickEvent('lock', { actions: [lock] }))

      expect(fetch).toHaveBeenCalledExactlyOnceWith(`/api/vehicles/${VIN}/commands/lock`, {
        method: 'POST',
        credentials: 'same-origin',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ value: 'True' }),
      })
      const [title, options] = shown(scope)
      expect(title).toBe('Car left unlocked')
      expect(options).toMatchObject({
        body: 'Lock sent to the car.',
        tag: 'unlocked-parked',
        silent: true,
      })
      expect(scope.clients.openWindow).not.toHaveBeenCalled()
    })

    it('keeps climate on ten minutes more without opening the app', async () => {
      const fetch = stubFetch(Response.json({ active: true }))
      const scope = await loadWorker()
      const extend = {
        name: 'climate-extend',
        title: '+10 min',
        sent: 'Climate kept on for 10 more minutes.',
      }

      await dispatch(
        scope,
        'notificationclick',
        clickEvent('climate-extend', { actions: [extend] }),
      )

      expect(fetch).toHaveBeenCalledExactlyOnceWith(`/api/vehicles/${VIN}/climate-run/extend`, {
        method: 'POST',
        credentials: 'same-origin',
        headers: { 'Content-Type': 'application/json' },
        body: '{}',
      })
      expect(shown(scope)[1]).toMatchObject({
        body: 'Climate kept on for 10 more minutes.',
        silent: true,
      })
      expect(scope.clients.openWindow).not.toHaveBeenCalled()
    })

    it('skips the run a climate schedule is about to start, and no other', async () => {
      const fetch = stubFetch(Response.json({ id: 4 }))
      const scope = await loadWorker()
      const skip = { name: 'climate-skip', title: 'Skip this time', sent: 'Skipped.' }

      await dispatch(
        scope,
        'notificationclick',
        clickEvent('climate-skip', {
          category: 'climate-schedule-soon-4-20261009T0530',
          actions: [skip],
        }),
      )

      expect(fetch).toHaveBeenCalledExactlyOnceWith(
        `/api/vehicles/${VIN}/climate-schedules/4/skip`,
        {
          method: 'POST',
          credentials: 'same-origin',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ runUtc: '2026-10-09T05:30:00Z' }),
        },
      )
      expect(shown(scope)[1]).toMatchObject({ body: 'Skipped.', silent: true })
      expect(scope.clients.openWindow).not.toHaveBeenCalled()
    })

    it('opens the app for a skip button that names no run', async () => {
      const fetch = stubFetch()
      const scope = await loadWorker()
      const skip = { name: 'climate-skip', title: 'Skip this time', sent: 'Skipped.' }

      await dispatch(
        scope,
        'notificationclick',
        clickEvent('climate-skip', { category: 'climate-schedule', actions: [skip] }),
      )

      expect(fetch).not.toHaveBeenCalled()
      expect(scope.clients.openWindow).toHaveBeenCalled()
    })

    it('switches climate off again once a schedule started it', async () => {
      const fetch = stubFetch(Response.json({}))
      const scope = await loadWorker()
      const off = { name: 'climate-off', title: 'Switch off', sent: 'Switch-off sent.' }

      await dispatch(scope, 'notificationclick', clickEvent('climate-off', { actions: [off] }))

      expect(fetch.mock.calls[0]![0]).toBe(`/api/vehicles/${VIN}/commands/climate`)
      expect(fetch.mock.calls[0]![1]!.body).toBe(JSON.stringify({ value: 'off' }))
      expect(shown(scope)[1]).toMatchObject({ body: 'Switch-off sent.', silent: true })
    })

    // Otherwise "starts soon" stays in the tray, with a button for a run that has started.
    it('has "climate is on" take the place of "climate starts soon"', async () => {
      const scope = await loadWorker()

      for (const category of [
        'climate-schedule-soon-4-20261009T0530',
        'climate-schedule-started',
        'climate-schedule',
      ])
        await dispatch(scope, 'push', pushEvent({ title: 't', category }))

      const tags = [0, 1, 2].map((call) => shown(scope, call)[1].tag)
      expect(tags).toEqual(['climate-schedule', 'climate-schedule', 'climate-schedule'])
    })

    it.each(['winter', 'summer'])(
      'says the %s tyres the reminder asked for were fitted without opening the app',
      async (set) => {
        const fetch = stubFetch(Response.json({ fitted: set }))
        const scope = await loadWorker()
        const fitted = { name: 'tyres-fitted', title: 'Fitted', sent: 'Noted as fitted.' }

        await dispatch(
          scope,
          'notificationclick',
          clickEvent('tyres-fitted', { category: `tyre-season-${set}`, actions: [fitted] }),
        )

        expect(fetch).toHaveBeenCalledExactlyOnceWith(`/api/vehicles/${VIN}/tyre-set/fitted`, {
          method: 'POST',
          credentials: 'same-origin',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ fitted: set }),
        })
        expect(shown(scope)[1]).toMatchObject({ body: fitted.sent, silent: true })
      },
    )

    it('opens the app for a tyres button that names no set', async () => {
      const fetch = stubFetch()
      const scope = await loadWorker()
      const fitted = { name: 'tyres-fitted', title: 'Fitted', sent: 'Noted as fitted.' }

      await dispatch(
        scope,
        'notificationclick',
        clickEvent('tyres-fitted', { category: 'tyre-season', actions: [fitted] }),
      )

      expect(fetch).not.toHaveBeenCalled()
      expect(scope.clients.openWindow).toHaveBeenCalled()
    })

    it('books a front defrost before the usual departure without opening the app', async () => {
      const fetch = stubFetch(Response.json({ id: 9 }))
      const scope = await loadWorker()
      const defrost = {
        name: 'frost-defrost',
        title: 'Defrost first',
        sent: 'Front defrost booked for before you leave.',
      }

      await dispatch(
        scope,
        'notificationclick',
        clickEvent('frost-defrost', { actions: [defrost] }),
      )

      expect(fetch).toHaveBeenCalledExactlyOnceWith(
        `/api/vehicles/${VIN}/climate-schedules/defrost-before-departure`,
        {
          method: 'POST',
          credentials: 'same-origin',
          headers: { 'Content-Type': 'application/json' },
          body: '{}',
        },
      )
      expect(shown(scope)[1]).toMatchObject({ body: defrost.sent, silent: true })
      expect(scope.clients.openWindow).not.toHaveBeenCalled()
    })

    it.each([
      ['the server refuses', () => stubFetch(new Response(null, { status: 409 }))],
      [
        'there is no connection',
        () =>
          vi.stubGlobal(
            'fetch',
            vi.fn<() => Promise<Response>>().mockRejectedValue(new TypeError('Failed to fetch')),
          ),
      ],
    ])('opens the app when %s', async (_, stub) => {
      stub()
      const scope = await loadWorker()

      await dispatch(scope, 'notificationclick', clickEvent('lock', { actions: [lock] }))

      expect(scope.registration.showNotification).not.toHaveBeenCalled()
      expect(scope.clients.openWindow).toHaveBeenCalledWith(`${ORIGIN}/`)
    })

    it('logs the maintenance item as done today, at the odometer the car reports now', async () => {
      vi.useFakeTimers({ now: new Date(2026, 10, 18, 23, 30), toFake: ['Date'] })
      const fetch = stubFetch(
        Response.json({ odometerKm: 48123.4 }),
        Response.json({ item: {}, entry: {} }),
      )
      const scope = await loadWorker()

      await dispatch(
        scope,
        'notificationclick',
        clickEvent('maintenance-done', { maintenanceItemId: 12, actions: [done] }),
      )
      vi.useRealTimers()

      expect(fetch.mock.calls[0]![0]).toBe(`/api/vehicles/${VIN}/status`)
      const [path, init] = fetch.mock.calls[1]!
      expect(path).toBe(`/api/vehicles/${VIN}/maintenance/12/log`)
      expect(JSON.parse(init!.body as string)).toEqual({
        performedAt: '2026-11-18',
        odometerKm: 48123.4,
        notes: null,
      })
      expect(shown(scope)[1].body).toBe('Logged as done today.')
    })

    it('logs nothing when the odometer cannot be read, and opens the app', async () => {
      const fetch = stubFetch(new Response(null, { status: 401 }))
      const scope = await loadWorker()

      await dispatch(
        scope,
        'notificationclick',
        clickEvent('maintenance-done', { maintenanceItemId: 12, actions: [done] }),
      )

      expect(fetch).toHaveBeenCalledOnce()
      expect(scope.clients.openWindow).toHaveBeenCalled()
    })

    it('treats a button the push did not name as a plain click', async () => {
      const fetch = stubFetch()
      const scope = await loadWorker()

      await dispatch(scope, 'notificationclick', clickEvent('unlock', { actions: [lock] }))

      expect(fetch).not.toHaveBeenCalled()
      expect(scope.navigator.clearAppBadge).toHaveBeenCalled()
      expect(scope.clients.openWindow).toHaveBeenCalledWith(`${ORIGIN}/`)
    })
  })

  describe('opening a page', () => {
    async function navigationRoute() {
      await loadWorker()
      const route = vi
        .mocked(registerRoute)
        .mock.calls.map((call) => call[0])
        .find((r) => r instanceof NavigationRoute)
      expect(route).toBeDefined()
      return route as unknown as NavigationRoute & {
        handler: unknown
        options: { denylist: RegExp[] }
      }
    }

    it("serves every page from the worker's copy of the app, so it opens without a signal", async () => {
      const route = await navigationRoute()

      expect(createHandlerBoundToURL).toHaveBeenCalledWith('/index.html')
      expect(route.handler).toBe(vi.mocked(createHandlerBoundToURL).mock.results[0]!.value)
    })

    it.each(['/api/auth/oidc/login', '/api/reference', '/hubs/telemetry'])(
      'leaves %s to the server',
      async (path) => {
        const route = await navigationRoute()
        expect(route.options.denylist.some((pattern) => pattern.test(path))).toBe(true)
      },
    )

    it.each(['/', '/map', '/trip-log', '/login', '/apiary'])(
      'takes %s, a page of the app',
      async (path) => {
        const route = await navigationRoute()
        expect(route.options.denylist.some((pattern) => pattern.test(path))).toBe(false)
      },
    )
  })

  type Matcher = (o: { url: URL; request: { destination: string } }) => boolean
  interface Plugin {
    cacheWillUpdate?: (p: { response: Response }) => Promise<Response | null>
    fetchDidSucceed?: unknown
    options?: Record<string, unknown>
  }
  interface Strategy {
    kind: string
    options: { cacheName: string; plugins: Plugin[] }
  }

  // The route the worker registered for a cache, as the matcher and the strategy it was given.
  async function cachedRoute(cacheName: string) {
    await loadWorker()
    const call = vi
      .mocked(registerRoute)
      .mock.calls.find(
        (c) => (c[1] as unknown as Strategy | undefined)?.options?.cacheName === cacheName,
      )
    expect(call).toBeDefined()
    return { matches: call![0] as unknown as Matcher, strategy: call![1] as unknown as Strategy }
  }

  describe('saved API answers', () => {
    const at = (href: string) => ({ url: new URL(href), request: { destination: '' } })

    it('asks the server first and keeps its answers to stand in without one', async () => {
      const { strategy } = await cachedRoute('garagestack-api')

      expect(strategy.kind).toBe('network-first')
      expect(strategy.options.plugins.some((p) => p.fetchDidSucceed)).toBe(true)
    })

    it.each([
      `${ORIGIN}/api/vehicles`,
      `${ORIGIN}/api/vehicles/FAKEVN00000000001/stats/daily?from=2026-11-01&to=2026-11-18`,
      `${ORIGIN}/api/vehicles/FAKEVN00000000001/trips/log?from=a&to=b`,
    ])('keeps %s', async (href) => {
      const { matches } = await cachedRoute('garagestack-api')

      expect(matches(at(href))).toBe(true)
    })

    it.each([
      ['the log viewer', `${ORIGIN}/api/logs`],
      ['the session check', `${ORIGIN}/api/auth/me`],
      ['the same path on another site', 'https://elsewhere.example/api/vehicles'],
    ])('leaves %s alone', async (_, href) => {
      const { matches } = await cachedRoute('garagestack-api')

      expect(matches(at(href))).toBe(false)
    })

    it('holds the cache to 300 answers and three months', async () => {
      const { strategy } = await cachedRoute('garagestack-api')
      const expiration = strategy.options.plugins.find((p) => p.options)!

      expect(expiration.options).toMatchObject({
        maxEntries: 300,
        maxAgeSeconds: 90 * 24 * 60 * 60,
        purgeOnQuotaError: true,
      })
    })
  })

  describe('vector basemap', () => {
    const at = (href: string) => ({ url: new URL(href), request: { destination: '' } })

    it('keeps what the map has shown of the basemap, a month at most', async () => {
      const { matches, strategy } = await cachedRoute('garagestack-basemap')

      expect(matches(at('https://tiles.openfreemap.org/planet/20261101/14/8414/5394.pbf'))).toBe(
        true,
      )
      expect(matches(at('https://tiles.openfreemap.org/styles/liberty'))).toBe(true)
      expect(strategy.options.plugins.find((p) => p.options)!.options).toMatchObject({
        maxEntries: 400,
        maxAgeSeconds: 30 * 24 * 60 * 60,
      })
    })

    it('leaves the raster tiles and the app itself alone', async () => {
      const { matches } = await cachedRoute('garagestack-basemap')

      expect(matches(at('https://tile.openstreetmap.org/14/8414/5394.png'))).toBe(false)
      expect(matches(at(`${ORIGIN}/assets/index.js`))).toBe(false)
    })
  })

  describe('map renderer', () => {
    const at = (href: string) => ({ url: new URL(href), request: { destination: 'script' } })

    it('keeps the renderer once a map has loaded it, used as is', async () => {
      const { matches, strategy } = await cachedRoute('garagestack-map-renderer')

      expect(strategy.kind).toBe('cache-first')
      expect(matches(at(`${ORIGIN}/assets/maplibreLayer-4n2PAy1z.js`))).toBe(true)
      expect(matches(at(`${ORIGIN}/assets/maplibre-gl-worker-Dlv-oLtU.js`))).toBe(true)
      expect(matches(at(`${ORIGIN}/assets/index-abc.js`))).toBe(false)
      expect(matches(at('https://elsewhere.example/assets/maplibreLayer.js'))).toBe(false)
    })
  })

  describe('map tiles', () => {
    const tileRoute = () => cachedRoute('garagestack-map-tiles')

    const at = (href: string, destination = 'image') => ({
      url: new URL(href),
      request: { destination },
    })

    it('keeps the raster tiles the page shows', async () => {
      const { matches, strategy } = await tileRoute()

      expect(matches(at('https://tile.openstreetmap.org/14/8414/5394.png'))).toBe(true)
      expect(strategy.options.cacheName).toBe('garagestack-map-tiles')
    })

    it.each([
      ['a vector tile', 'https://tiles.openfreemap.org/planet/14/8414/5394.pbf', 'image'],
      ['the API', 'https://garage.example/api/vehicles', ''],
      ['a page on the tile host', 'https://tile.openstreetmap.org/', 'document'],
    ])('leaves %s alone', async (_, href, destination) => {
      const { matches } = await tileRoute()

      expect(matches(at(href, destination))).toBe(false)
    })

    it('keeps a whole tile but not an opaque or failed answer', async () => {
      const { strategy } = await tileRoute()
      const keep = strategy.options.plugins.find((p) => p.cacheWillUpdate)!.cacheWillUpdate!
      const tile = new Response('png', { status: 200 })

      expect(await keep({ response: tile })).toBe(tile)
      expect(await keep({ response: new Response(null, { status: 404 }) })).toBeNull()
      expect(await keep({ response: { status: 0 } as Response })).toBeNull()
    })

    it('holds the cache to about 150 tiles and a month', async () => {
      const { strategy } = await tileRoute()
      const expiration = strategy.options.plugins.find((p) => p.options)!

      expect(expiration.options).toMatchObject({
        maxEntries: 150,
        maxAgeSeconds: 30 * 24 * 60 * 60,
        purgeOnQuotaError: true,
      })
    })
  })
})
