import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { enableAutoUnmount, flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia, type Pinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import RoutesView from '../RoutesView.vue'
import { favouriteRoutesApi } from '@/services/favouriteRoutesApi'
import { vehicleApi, type Vehicle } from '@/services/vehicleApi'
import { favouriteRoute, runSummary } from '@/services/__tests__/favouriteRouteFixtures'
import { logEntry } from '@/services/__tests__/tripLogFixtures'
import { WIDE_MEDIA_QUERY } from '@/utils/viewport'
import { InlineTeleport } from '@/__tests__/inlineTeleport'

vi.mock('@/services/favouriteRoutesApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/services/favouriteRoutesApi')>()
  return {
    ...actual,
    favouriteRoutesApi: {
      list: vi.fn<typeof actual.favouriteRoutesApi.list>(),
      runs: vi.fn<typeof actual.favouriteRoutesApi.runs>(),
      create: vi.fn<typeof actual.favouriteRoutesApi.create>(),
      update: vi.fn<typeof actual.favouriteRoutesApi.update>(),
      remove: vi.fn<typeof actual.favouriteRoutesApi.remove>(),
    },
  }
})

vi.mock('@/services/vehicleApi', () => ({
  vehicleApi: { list: vi.fn<() => Promise<Vehicle[]>>() },
}))

const routeParams = vi.hoisted(() => ({ params: {} as Record<string, string> }))
vi.mock('vue-router', () => ({ useRoute: () => routeParams }))

enableAutoUnmount(afterEach)

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
const car = { id: 1, vin: 'FAKEVN00000000001', vehicleType: 'bev' } as Vehicle
const utrecht = favouriteRoute()
const haarlem = favouriteRoute({
  id: 2,
  name: 'Home to Haarlem',
  bothWays: false,
  summary: runSummary({ runs: 1, typicalSeconds: 23 * 60, typicalDistanceKm: 30.3 }),
})

// Handed to the mount and to every store the test reads, as the trip log's spec does.
let pinia: Pinia

function wideWindow(wide: boolean) {
  vi.stubGlobal('matchMedia', (query: string) => ({
    matches: wide && query === WIDE_MEDIA_QUERY,
    media: query,
    addEventListener: () => {},
    removeEventListener: () => {},
  }))
}

async function mountView() {
  const wrapper = mount(RoutesView, {
    global: {
      plugins: [i18n, pinia],
      stubs: {
        FontAwesomeIcon: true,
        StatsChartCard: true,
        RouterLink: { props: ['to'], template: '<a class="router-link"><slot /></a>' },
        teleport: InlineTeleport,
      },
    },
  })
  await flushPromises()
  return wrapper
}

describe('RoutesView', () => {
  beforeEach(() => {
    localStorage.clear()
    pinia = createPinia()
    setActivePinia(pinia)
    vi.clearAllMocks()
    routeParams.params = {}
    wideWindow(true)
    vi.mocked(vehicleApi.list).mockResolvedValue([car])
    vi.mocked(favouriteRoutesApi.list).mockResolvedValue([utrecht, haarlem])
    vi.mocked(favouriteRoutesApi.runs).mockImplementation(async (_vin, id) => ({
      route: id === 1 ? utrecht : haarlem,
      runs: [logEntry({ id: 10 + id })],
    }))
  })

  afterEach(() => vi.unstubAllGlobals())

  it("lists the car's routes with how often and how long, and shows the first beside them", async () => {
    const wrapper = await mountView()

    const rows = wrapper.findAll('.favourite-route-item')
    expect(rows.map((r) => r.get('.favourite-route-item__name').text())).toEqual([
      'Home to Utrecht',
      'Home to Haarlem',
    ])
    expect(rows[0]!.text()).toContain('3 runs')
    expect(rows[0]!.text()).toContain('29 min')
    expect(rows[1]!.text()).toContain('1 run')
    expect(favouriteRoutesApi.runs).toHaveBeenCalledWith(car.vin, 1)
    expect(wrapper.get('.list-detail__panel .list-detail-item__title').text()).toBe(
      'Home to Utrecht',
    )
  })

  it('opens on the route a link names, and loads its runs once', async () => {
    routeParams.params = { id: '2' }
    const wrapper = await mountView()

    expect(wrapper.get('.list-detail__panel .list-detail-item__title').text()).toBe(
      'Home to Haarlem',
    )
    await wrapper.findAll('.list-row__select')[0]!.trigger('click')
    await wrapper.findAll('.list-row__select')[1]!.trigger('click')
    await flushPromises()

    expect(vi.mocked(favouriteRoutesApi.runs).mock.calls.filter(([, id]) => id === 2)).toHaveLength(
      1,
    )
  })

  it('tells how to save a route while there are none', async () => {
    vi.mocked(favouriteRoutesApi.list).mockResolvedValue([])
    const wrapper = await mountView()

    expect(wrapper.get('.favourite-routes-empty').text()).toContain(en.routes.empty)
    expect(wrapper.get('.favourite-routes-empty .router-link').text()).toBe(en.routes.openTripLog)
  })

  it('opens a picked route in a dialog on a phone', async () => {
    wideWindow(false)
    const wrapper = await mountView()
    expect(wrapper.find('.list-detail__panel').exists()).toBe(false)

    await wrapper.findAll('.list-row__select')[1]!.trigger('click')
    await flushPromises()

    expect(wrapper.get('[role="dialog"] .list-detail-item__title').text()).toBe('Home to Haarlem')
  })

  it('opens the edit dialog on the route shown', async () => {
    const wrapper = await mountView()

    await wrapper
      .findAll('button')
      .find((b) => b.text() === en.routes.edit)!
      .trigger('click')
    await flushPromises()

    expect((wrapper.get('#favourite-route-name').element as HTMLInputElement).value).toBe(
      'Home to Utrecht',
    )
  })

  it('asks for the runs again once a change to the route is saved, as its ends may count others', async () => {
    vi.mocked(favouriteRoutesApi.update).mockResolvedValue({ ...utrecht, radiusMeters: 500 })
    const wrapper = await mountView()
    expect(vi.mocked(favouriteRoutesApi.runs).mock.calls).toEqual([[car.vin, 1]])

    await wrapper
      .findAll('button')
      .find((b) => b.text() === en.routes.edit)!
      .trigger('click')
    await wrapper
      .findAll('[role="dialog"] button')
      .find((b) => b.text() === en.routes.form.save)!
      .trigger('click')
    await flushPromises()

    expect(vi.mocked(favouriteRoutesApi.runs).mock.calls).toEqual([
      [car.vin, 1],
      [car.vin, 1],
    ])
    expect(wrapper.find('#favourite-route-name').exists()).toBe(false)
  })
})
