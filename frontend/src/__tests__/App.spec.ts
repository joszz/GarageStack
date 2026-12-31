import { afterEach, beforeEach, describe, it, expect, vi } from 'vitest'
import { defineComponent, ref } from 'vue'
import { flushPromises, mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import { createMemoryHistory, createRouter } from 'vue-router'
import App from '../App.vue'
import { resetConnection } from '@/composables/useConnection'
import { setBrowserOnline } from '@/composables/__tests__/connectionStub'
import type { SignalRCallbacks } from '@/composables/useSignalR'

const session = vi.hoisted(() => ({ authenticated: false }))

vi.mock('@/stores/auth', () => ({
  useAuthStore: () => ({
    isAuthenticated: session.authenticated,
    username: 'demo',
    logout: vi.fn<() => void>(),
  }),
}))

const vehicle = vi.hoisted(() => ({
  type: 'bev',
  active: null as { id: number } | null,
  status: null as { isAvailable: boolean | null } | null,
}))
// What the routed page is keyed on, reactive so a test can play the list arriving or a switch.
const live = vi.hoisted(() => ({
  state: null as { activeVin: string | null; switchCount: number; refreshing: boolean } | null,
}))

vi.mock('@/stores/vehicle', async () => {
  const { reactive } = await import('vue')
  live.state = reactive({ activeVin: null, switchCount: 0, refreshing: false })
  const state = live.state
  return {
    useVehicleStore: () => ({
      currentStatus: vehicle.status,
      activeVehicle: vehicle.active,
      get activeVin() {
        return state.activeVin
      },
      get switchCount() {
        return state.switchCount
      },
      get refreshing() {
        return state.refreshing
      },
      vehicles: [],
      hasMultipleVehicles: false,
      effectiveVehicleType: vehicle.type,
      loading: false,
    }),
  }
})

vi.mock('@/composables/useNotifications', () => ({
  prependNotification: vi.fn<() => void>(),
  useNotifications: () => ({
    notifications: ref([]),
    unreadCount: ref(0),
    panelOpen: ref(false),
    loading: ref(false),
    fetchError: ref(null),
    actionError: ref(null),
    fetchNotifications: vi.fn<() => void>(),
    togglePanel: vi.fn<() => void>(),
    closePanel: vi.fn<() => void>(),
    archiveNotification: vi.fn<() => void>(),
    archiveAllNotifications: vi.fn<() => void>(),
    deleteNotification: vi.fn<() => void>(),
    deleteAllNotifications: vi.fn<() => void>(),
  }),
}))

const signalR = vi.hoisted(() => ({
  start: vi.fn<(vehicleId: number) => void>(),
  callbacks: null as SignalRCallbacks | null,
}))

vi.mock('@/composables/useSignalR', () => ({
  useSignalR: (callbacks: SignalRCallbacks) => {
    signalR.callbacks = callbacks
    return {
      connected: ref(false),
      start: signalR.start,
      stop: vi.fn<() => void>(),
    }
  },
}))

const climateRun = vi.hoisted(() => ({ onChanged: vi.fn<(vehicleId: number) => void>() }))

vi.mock('@/stores/climateRun', () => ({ useClimateRunStore: () => climateRun }))

const gateway = vi.hoisted(() => ({ signedIn: null as boolean | null }))

vi.mock('@/services/gatewayApi', () => ({
  gatewayApi: { get: () => Promise.resolve({ signedIn: gateway.signedIn }) },
}))

vi.mock('@/composables/useBrowserNotifications', () => ({
  useBrowserNotifications: () => ({ show: vi.fn<() => void>() }),
}))

// How a phone gets around (Settings > General), and whether the screen is a phone's, both
// reactive so a test can change them on a mounted page.
const shell = vi.hoisted(() => ({
  ui: null as { phoneNavigation: 'menu' | 'bar' } | null,
  phone: null as { value: boolean } | null,
}))

vi.mock('@/stores/settingsUi', async () => {
  const { reactive } = await import('vue')
  shell.ui = reactive({ phoneNavigation: 'menu' as 'menu' | 'bar' })
  return { useUiSettingsStore: () => shell.ui }
})

vi.mock('@/composables/useMediaQuery', async () => {
  const { ref } = await import('vue')
  const phone = ref(true)
  shell.phone = phone
  return { useMediaQuery: () => phone }
})

vi.mock('@/composables/useFavicon', () => ({ useFavicon: vi.fn<() => void>() }))
vi.mock('@/composables/useAvatarPaint', () => ({ useAvatarPaint: vi.fn<() => void>() }))
vi.mock('@/composables/useScreenWakeLock', () => ({ useScreenWakeLock: vi.fn<() => void>() }))
vi.mock('@/composables/usePhoneGpsRecorder', () => ({ usePhoneGpsRecorder: vi.fn<() => void>() }))
vi.mock('@/composables/useVehicleNotificationTidy', () => ({
  useVehicleNotificationTidy: vi.fn<() => void>(),
}))

// Its template imports the app icon from public/, which only Vite resolves.
vi.mock('@/components/PwaInstallModal.vue', () => ({ default: { render: () => null } }))

const i18n = createI18n({ legacy: false, locale: 'en', missingWarn: false, fallbackWarn: false })
const Page = defineComponent({ render: () => null })

// What opens the menu on a phone: the top bar's menu button, or More in the bottom bar.
const MENU_BUTTON = '.hamburger'
const MORE = '.bottom-nav__more'

// `navigation` is the setting the page mounts with. `attach` puts the page in the document, which
// focus needs, and focuses the button that opens the menu before pressing it, as a finger or a key
// would.
async function mountAt(
  path: string,
  { attach = false, navigation = 'menu' as 'menu' | 'bar' } = {},
) {
  shell.ui!.phoneNavigation = navigation
  shell.phone!.value = true
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', component: Page },
      { path: '/map', component: Page },
      { path: '/planner', name: 'planner', component: Page },
      { path: '/login', name: 'login', component: Page },
    ],
  })
  await router.push(path)
  const wrapper = mount(App, {
    attachTo: attach ? document.body : undefined,
    global: {
      plugins: [i18n, router],
      stubs: {
        FontAwesomeIcon: true,
        AppMeta: true,
        SettingsButton: true,
        AccountModal: true,
        UserAvatar: true,
        SidebarStatus: true,
        NotificationPanel: true,
        DemoBanner: true,
        PwaInstallModal: true,
      },
    },
  })
  const opener = navigation === 'bar' ? MORE : MENU_BUTTON
  if (attach) wrapper.get<HTMLElement>(opener).element.focus()
  await wrapper.get(opener).trigger('click')
  expect(wrapper.find('.sidebar--open').exists()).toBe(true)
  return wrapper
}

describe('App mobile menu', () => {
  it('closes when the brand is tapped on the dashboard it links to', async () => {
    const wrapper = await mountAt('/')

    await wrapper.find('.sidebar-brand').trigger('click')
    await flushPromises()

    expect(wrapper.find('.sidebar--open').exists()).toBe(false)
    expect(wrapper.find(MENU_BUTTON).attributes('aria-expanded')).toBe('false')
  })

  it("closes when the current page's own entry is tapped", async () => {
    const wrapper = await mountAt('/map')

    await wrapper.find('.sidebar-nav a[href="/map"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('.sidebar--open').exists()).toBe(false)
  })

  it('stays open for a button in the drawer', async () => {
    const wrapper = await mountAt('/')

    await wrapper.find('.sidebar-notif-btn').trigger('click')
    await flushPromises()

    expect(wrapper.find('.sidebar--open').exists()).toBe(true)
  })

  it('takes focus into the menu when it opens, and gives it back to its button when it closes', async () => {
    const wrapper = await mountAt('/', { attach: true })
    await flushPromises()
    expect(document.activeElement).toBe(wrapper.get('#app-sidebar').element)

    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }))
    await flushPromises()

    expect(wrapper.find('.sidebar--open').exists()).toBe(false)
    expect(document.activeElement).toBe(wrapper.get(MENU_BUTTON).element)
    wrapper.unmount()
  })

  // A large phone turned on its side, or a foldable opened, shows the menu beside the page, where
  // it is no dialog to keep Tab in.
  it('closes once the screen is no longer a phone', async () => {
    const wrapper = await mountAt('/')

    shell.phone!.value = false
    await flushPromises()

    expect(wrapper.find('.sidebar--open').exists()).toBe(false)
  })

  it('keeps all the pages in the drawer, and has no bottom bar', async () => {
    const wrapper = await mountAt('/')

    expect(wrapper.find('.bottom-nav').exists()).toBe(false)
    expect(wrapper.get('.app-layout').classes()).not.toContain('app-layout--bottom-bar')
    expect(wrapper.findAll('.sidebar-nav a').map((a) => a.attributes('href'))).toEqual([
      '/',
      '/statistics',
      '/map',
      '/trip-log',
      '/charge-history',
      '/planner',
      '/logs',
    ])
  })
})

describe('App top bar', () => {
  // On a phone the page's own buttons land in the slot; with the bell they form one evenly spaced
  // group, the slot coming first so the bell stays at the far end.
  it('keeps the bell in one group with the teleported buttons, after them', async () => {
    const wrapper = await mountAt('/')

    const group = wrapper.find('.mobile-topbar__actions')
    const children = group.element.children
    expect(children).toHaveLength(2)
    expect(children[0]?.id).toBe('mobile-topbar-page-actions')
    expect(children[1]?.classList.contains('notif-bell')).toBe(true)
  })

  // The Refresh button is in the menu, which stays open after the press: the line runs from then,
  // and on when the menu is shut.
  it('runs the line under the bar while the data is refreshed, with the menu open or shut', async () => {
    const wrapper = await mountAt('/')
    const line = wrapper.get('.refresh-bar')
    expect(line.classes()).not.toContain('refresh-bar--running')

    live.state!.refreshing = true
    await flushPromises()
    expect(line.classes()).toContain('refresh-bar--running')

    await wrapper.find(MENU_BUTTON).trigger('click')
    expect(wrapper.get('.refresh-bar').element).toBe(line.element)
    expect(line.classes()).toContain('refresh-bar--running')

    live.state!.refreshing = false
    await flushPromises()
    expect(line.classes()).toContain('refresh-bar--done')
  })

  // The page's heading takes the room the app's car icon had: home is in the menu.
  it('gives the page heading the bar beside the menu button', async () => {
    const wrapper = await mountAt('/')

    const bar = wrapper.get('.mobile-topbar').element.children
    expect(bar[0]?.classList.contains('hamburger')).toBe(true)
    expect(bar[1]?.id).toBe('mobile-topbar-title')
  })

  // With the bottom bar, More opens the menu, so the top bar starts with the page's heading.
  it('starts with the page heading when the bottom bar opens the menu', async () => {
    const wrapper = await mountAt('/', { navigation: 'bar' })

    const bar = wrapper.get('.mobile-topbar').element.children
    expect(bar[0]?.id).toBe('mobile-topbar-title')
    expect(wrapper.find(MENU_BUTTON).exists()).toBe(false)
  })
})

describe('App bottom bar', () => {
  const bar = { navigation: 'bar' } as const

  it("links the four main pages in the menu's order, then More", async () => {
    const wrapper = await mountAt('/', bar)

    expect(wrapper.get('.app-layout').classes()).toContain('app-layout--bottom-bar')
    const items = wrapper.get('.bottom-nav').element.children
    expect(
      [...items].map((item) => item.getAttribute('href') ?? item.tagName.toLowerCase()),
    ).toEqual(['/', '/statistics', '/map', '/trip-log', 'button'])
  })

  it('names the bar, and the sheet it opens, for a screen reader', async () => {
    const wrapper = await mountAt('/', bar)

    expect(wrapper.get('.bottom-nav').attributes('aria-label')).toBe('nav.mainLabel')
    expect(wrapper.get('#app-sidebar').attributes('aria-label')).toBe('nav.menuLabel')
    expect(wrapper.get(MORE).attributes('aria-controls')).toBe('app-sidebar')
  })

  it('marks the page that is open, and More as expanded while its sheet is', async () => {
    const wrapper = await mountAt('/map', bar)

    const open = wrapper.findAll('.bottom-nav .active')
    expect(open.map((item) => item.attributes('href'))).toEqual(['/map'])
    expect(wrapper.get(MORE).attributes('aria-expanded')).toBe('true')

    await wrapper.get(MORE).trigger('click')
    expect(wrapper.get(MORE).attributes('aria-expanded')).toBe('false')
  })

  // The planner is in the sheet only, so More stands for it.
  it('marks More on a page only the menu has', async () => {
    const wrapper = await mountAt('/planner', bar)

    expect(wrapper.findAll('.bottom-nav .active').map((item) => item.element)).toEqual([
      wrapper.get(MORE).element,
    ])
  })

  it('takes focus into the sheet when it opens, and gives it back to More when it closes', async () => {
    const wrapper = await mountAt('/', { ...bar, attach: true })
    await flushPromises()
    expect(document.activeElement).toBe(wrapper.get('#app-sidebar').element)

    await wrapper.get('.sidebar-backdrop').trigger('click')
    await flushPromises()

    expect(document.activeElement).toBe(wrapper.get(MORE).element)
    wrapper.unmount()
  })

  it('leaves the pages the bar has out of the sheet, and keeps the rest', async () => {
    const wrapper = await mountAt('/', bar)

    const links = (selector: string) =>
      wrapper.findAll(selector).map((li) => li.find('a').attributes('href'))
    expect(links('.sidebar-nav__in-bar')).toEqual(['/', '/statistics', '/map', '/trip-log'])
    const kept = wrapper.findAll('.sidebar-nav li:not(.sidebar-nav__in-bar) a')
    expect(kept.map((a) => a.attributes('href'))).toEqual(['/charge-history', '/planner', '/logs'])
  })

  it('closes on Escape', async () => {
    const wrapper = await mountAt('/', bar)

    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }))
    await flushPromises()

    expect(wrapper.find('.sidebar--open').exists()).toBe(false)
  })

  // A choice made in the settings applies at once, without a reload.
  it('follows the setting on a page already open', async () => {
    const wrapper = await mountAt('/', bar)

    shell.ui!.phoneNavigation = 'menu'
    await flushPromises()

    expect(wrapper.find('.bottom-nav').exists()).toBe(false)
    expect(wrapper.find(MENU_BUTTON).exists()).toBe(true)
  })
})

describe('App menu buttons', () => {
  // There is no footer: Settings sits with the menu's other buttons, before the account, and the
  // version closes the menu, on every screen size. Log out is in the account.
  it('holds Settings before the account and the version at the end', async () => {
    const wrapper = await mountAt('/')

    expect(wrapper.find('footer').exists()).toBe(false)
    const menu = wrapper.get('.sidebar-footer').element
    const settings = menu.querySelector('settings-button-stub')
    expect(settings?.nextElementSibling?.classList.contains('sidebar-account-btn')).toBe(true)
    expect(menu.lastElementChild?.tagName.toLowerCase()).toBe('app-meta-stub')
    expect(wrapper.find('.sidebar-logout-btn').exists()).toBe(false)
  })

  it('names the account on its button and opens it', async () => {
    const wrapper = await mountAt('/')
    const account = wrapper.get('.sidebar-account-btn')
    expect(account.text()).toBe('demo')
    expect(wrapper.get('account-modal-stub').attributes('open')).toBe('false')

    await account.trigger('click')

    expect(wrapper.get('account-modal-stub').attributes('open')).toBe('true')
  })
})

describe('App status row', () => {
  // The car's connection, Refresh and the data's age share one row in the menu, and the separate
  // fetched and recorded lines are gone.
  it('shows one status row instead of the separate lines', async () => {
    const wrapper = await mountAt('/')

    expect(wrapper.findAll('sidebar-status-stub')).toHaveLength(1)
    expect(wrapper.text()).not.toContain('common.recorded')
    expect(wrapper.text()).not.toContain('common.fetched')
  })
})

describe('App menu', () => {
  it('lists the charge history for a car that plugs in', async () => {
    vehicle.type = 'bev'
    const wrapper = await mountAt('/')

    expect(wrapper.find('.sidebar-nav a[href="/charge-history"]').exists()).toBe(true)
  })

  // A plain hybrid never charges from a plug.
  it('leaves the charge history out for a plain hybrid', async () => {
    vehicle.type = 'hev'
    const wrapper = await mountAt('/')

    expect(wrapper.find('.sidebar-nav a[href="/charge-history"]').exists()).toBe(false)
    vehicle.type = 'bev'
  })

  // Nothing of the server's log files is saved for offline use.
  it('leaves the log viewer out without the server, and lists it again once it is back', async () => {
    setBrowserOnline(false)
    const wrapper = await mountAt('/')
    expect(wrapper.find('.sidebar-nav a[href="/logs"]').exists()).toBe(false)

    vi.restoreAllMocks()
    resetConnection()
    await wrapper.vm.$nextTick()
    expect(wrapper.find('.sidebar-nav a[href="/logs"]').exists()).toBe(true)
  })
})

describe('App live updates', () => {
  afterEach(() => {
    session.authenticated = false
    vehicle.active = null
    signalR.start.mockClear()
  })

  // The vehicle store starts from the car this browser saved, so the car and the session are
  // there before anything changes; live updates must start all the same.
  it('starts for a car and a session that are there from the start', async () => {
    session.authenticated = true
    vehicle.active = { id: 7 }

    await mountAt('/')

    expect(signalR.start).toHaveBeenCalledWith(7)
  })

  it('does not start without a session', async () => {
    vehicle.active = { id: 7 }

    await mountAt('/')

    expect(signalR.start).not.toHaveBeenCalled()
  })

  it('hands a changed climate run on to the climate run store', async () => {
    await mountAt('/')

    signalR.callbacks?.onClimateRunChanged?.(7)

    expect(climateRun.onChanged).toHaveBeenCalledWith(7)
  })
})

describe('App routed page', () => {
  afterEach(() => {
    live.state!.activeVin = null
    live.state!.switchCount = 0
  })

  async function mountCounting() {
    let mounts = 0
    const Counted = defineComponent({
      mounted: () => {
        mounts += 1
      },
      render: () => null,
    })
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [{ path: '/', component: Counted }],
    })
    await router.push('/')
    mount(App, {
      global: {
        plugins: [i18n, router],
        stubs: {
          FontAwesomeIcon: true,
          AppMeta: true,
          SettingsButton: true,
          AccountModal: true,
          UserAvatar: true,
          SidebarStatus: true,
          NotificationPanel: true,
          DemoBanner: true,
          PwaInstallModal: true,
        },
      },
    })
    await flushPromises()
    return () => mounts
  }

  // After a sign-in the vehicle list arrives once the page is already up: a one-car install must
  // not mount it a second time for that.
  it('mounts the page once when the car becomes known after a sign-in', async () => {
    const mounts = await mountCounting()

    live.state!.activeVin = 'FAKEVN00000000001'
    await flushPromises()

    expect(mounts()).toBe(1)
  })

  it('mounts the page afresh when the user picks another car', async () => {
    live.state!.activeVin = 'FAKEVN00000000001'
    const mounts = await mountCounting()

    live.state!.activeVin = 'FAKEVN00000000002'
    live.state!.switchCount += 1
    await flushPromises()

    expect(mounts()).toBe(2)
  })
})

describe('App car status', () => {
  afterEach(() => {
    session.authenticated = false
    vehicle.active = null
    vehicle.status = null
    gateway.signedIn = null
  })

  async function statusProps() {
    session.authenticated = true
    vehicle.active = { id: 7 }
    const wrapper = await mountAt('/')
    await flushPromises()
    return wrapper.findComponent({ name: 'SidebarStatus' }).props()
  }

  it('shows a car that is offline on opening as offline straight away', async () => {
    vehicle.status = { isAvailable: false }
    gateway.signedIn = true

    expect(await statusProps()).toMatchObject({ available: false, gatewaySignedOut: false })
  })

  // No car sends anything while the gateway cannot sign in, so that is what the app says.
  it('passes on that the MG sign-in failed', async () => {
    vehicle.status = { isAvailable: false }
    gateway.signedIn = false

    expect(await statusProps()).toMatchObject({ gatewaySignedOut: true })
  })
})

describe('App keyboard focus', () => {
  // jsdom scrolls nothing, and has no scrollTo on an element.
  beforeEach(() => {
    Element.prototype.scrollTo = vi.fn<() => void>() as never
  })

  it('moves to the page on a navigation, not on the page it opened on', async () => {
    const wrapper = await mountAt('/', { attach: true })
    const page = wrapper.get('main').element
    expect(document.activeElement).not.toBe(page)

    await wrapper.get('.sidebar-nav a[href="/map"]').trigger('click')
    await flushPromises()

    expect(document.activeElement).toBe(page)
    wrapper.unmount()
  })

  it('starts with a link past the menu', async () => {
    const wrapper = await mountAt('/', { attach: true })
    const first = wrapper.get('a[href], button')
    expect(first.classes()).toContain('skip-link')

    await first.trigger('click')

    expect(document.activeElement).toBe(wrapper.get('main').element)
    wrapper.unmount()
  })
})
