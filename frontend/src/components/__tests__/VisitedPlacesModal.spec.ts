import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { enableAutoUnmount, flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia, type Pinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import VisitedPlacesModal from '../VisitedPlacesModal.vue'
import { ApiError } from '@/services/apiCore'
import { commutePlacesApi } from '@/services/commutePlacesApi'
import { tripLogApi } from '@/services/tripLogApi'
import { visitedPlacesApi } from '@/services/visitedPlacesApi'
import { visitedPlace } from '@/services/__tests__/visitedPlaceFixtures'
import { useCommutePlacesStore } from '@/stores/commutePlaces'
import { useTripLogStore } from '@/stores/tripLog'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { InlineTeleport } from '@/__tests__/inlineTeleport'

const push = vi.fn<(to: unknown) => void>()
vi.mock('vue-router', () => ({ useRouter: () => ({ push }) }))

vi.mock('@/services/visitedPlacesApi', () => ({
  visitedPlacesApi: {
    list: vi.fn<typeof visitedPlacesApi.list>(),
    visits: vi.fn<typeof visitedPlacesApi.visits>(),
  },
}))
vi.mock('@/services/commutePlacesApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/services/commutePlacesApi')>()
  return {
    ...actual,
    commutePlacesApi: { list: vi.fn<typeof actual.commutePlacesApi.list>() },
  }
})
vi.mock('@/services/tripLogApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/services/tripLogApi')>()
  return {
    ...actual,
    tripLogApi: { resolvePlaces: vi.fn<typeof actual.tripLogApi.resolvePlaces>() },
  }
})

// The map is Leaflet's business; a circle per place is all these tests look at.
vi.mock('@vue-leaflet/vue-leaflet', () => ({
  LMap: defineComponent({
    setup:
      (_, { slots }) =>
      () =>
        h('div', slots.default?.()),
  }),
  LCircleMarker: defineComponent({
    emits: ['click'],
    setup:
      (_, { emit }) =>
      () =>
        h('div', { class: 'circle', onClick: () => emit('click') }),
  }),
}))
vi.mock('@/composables/useBasemap', () => ({ useBasemap: () => undefined }))

enableAutoUnmount(afterEach)

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
const texts = en.visitedPlaces
const VIN = 'FAKEVN00000000001'
const period = { from: '2026-09-19T00:00:00.000Z', to: undefined }
const home = visitedPlace({
  latestTripId: 9,
  saved: { id: 4, kind: 'home', label: null },
  address: null,
  visits: 12,
})
const garage = visitedPlace()

let pinia: Pinia

async function mountOpen(periodPlaces = [home, garage]) {
  const wrapper = mount(VisitedPlacesModal, {
    props: { open: false, vin: VIN, period, periodLabel: 'This month', periodPlaces },
    global: {
      plugins: [i18n, pinia],
      stubs: { FontAwesomeIcon: true, CommutePlacesModal: true, teleport: InlineTeleport },
    },
  })
  await wrapper.setProps({ open: true })
  await flushPromises()
  return wrapper
}

type Wrapper = Awaited<ReturnType<typeof mountOpen>>
const rows = (wrapper: Wrapper) => wrapper.findAll('.visited-row')
const names = (wrapper: Wrapper) => wrapper.findAll('.visited-row__name').map((n) => n.text())
const button = (wrapper: Wrapper, text: string) =>
  wrapper.findAll('button').find((b) => b.text() === text)!

describe('VisitedPlacesModal', () => {
  beforeEach(() => {
    pinia = createPinia()
    setActivePinia(pinia)
    vi.clearAllMocks()
    vi.mocked(commutePlacesApi.list).mockResolvedValue([])
    vi.mocked(visitedPlacesApi.visits).mockResolvedValue([
      {
        tripId: 1,
        startedAt: '2026-10-05T08:30:00Z',
        arrivedAt: '2026-10-05T09:00:00Z',
        stayMinutes: 90,
        distanceKm: 12,
      },
    ])
  })

  it('lists the places of the period with how often, and finds one by its address', async () => {
    const wrapper = await mountOpen()

    expect(names(wrapper)).toEqual(['Home', 'Dorpsstraat 1, Utrecht'])
    expect(rows(wrapper)[1]!.text()).toContain('3 visits')
    expect(rows(wrapper)[1]!.text()).toContain('usually for 1h 30m')
    expect(wrapper.findAll('.circle')).toHaveLength(2)
    expect(visitedPlacesApi.list).not.toHaveBeenCalled()

    await wrapper.get('input[type="search"]').setValue('dorps')
    expect(names(wrapper)).toEqual(['Dorpsstraat 1, Utrecht'])
    expect(wrapper.findAll('.circle')).toHaveLength(1)

    await wrapper.get('input[type="search"]').setValue('zwolle')
    expect(wrapper.text()).toContain(texts.searchEmpty)
  })

  it('lists the places of every trip once asked, and says so when that fails', async () => {
    vi.mocked(visitedPlacesApi.list).mockRejectedValueOnce(new ApiError(500, '/visited-places'))
    const wrapper = await mountOpen([home])

    await button(wrapper, texts.all).trigger('click')
    await flushPromises()
    expect(wrapper.find('[role="alert"]').exists()).toBe(true)

    vi.mocked(visitedPlacesApi.list).mockResolvedValue([home, garage])
    await button(wrapper, en.common.retry).trigger('click')
    await flushPromises()
    expect(visitedPlacesApi.list).toHaveBeenLastCalledWith(VIN, {})
    expect(names(wrapper)).toHaveLength(2)
  })

  it('shows a place with its visits, and opens one in the trip log', async () => {
    const wrapper = await mountOpen()

    await wrapper.findAll('.circle')[1]!.trigger('click')
    await flushPromises()

    expect(visitedPlacesApi.visits).toHaveBeenCalledWith(VIN, 1, period)
    expect(wrapper.get('.visited-place__name').text()).toBe('Dorpsstraat 1, Utrecht')
    expect(rows(wrapper)).toHaveLength(1)

    await rows(wrapper)[0]!.trigger('click')

    expect(useTripLogStore(pinia).tripToShow).toBe(1)
    expect(useUiSettingsStore(pinia).tripLogPeriod).toEqual({ year: 2026, month: 9 })
    expect(push).toHaveBeenCalledWith({ name: 'tripLog' })
    expect(wrapper.emitted('close')).toHaveLength(1)
  })

  it('saves a spot nobody saved as a place, and offers no such thing for one that is', async () => {
    const wrapper = await mountOpen()
    await rows(wrapper)[0]!.trigger('click')
    expect(button(wrapper, texts.save)).toBeUndefined()
    await button(wrapper, texts.back).trigger('click')

    await rows(wrapper)[1]!.trigger('click')
    await button(wrapper, texts.save).trigger('click')

    const places = wrapper.findComponent({ name: 'CommutePlacesModal' })
    expect(places.props('open')).toBe(true)
    // Else a new place would start as home where there is one already.
    expect(commutePlacesApi.list).toHaveBeenCalledWith(VIN)
    expect(places.props('pick')).toEqual({ latitude: 52.0907, longitude: 5.1215 })
  })

  it('asks for every trip again once a place was saved', async () => {
    vi.mocked(visitedPlacesApi.list).mockResolvedValue([garage])
    const wrapper = await mountOpen()
    await button(wrapper, texts.all).trigger('click')
    await flushPromises()

    vi.mocked(visitedPlacesApi.list).mockResolvedValue([home])
    useCommutePlacesStore(pinia).revision++
    await flushPromises()

    expect(names(wrapper)).toEqual(['Home'])
  })

  it('looks up an address nobody asked for yet, unless place names are off', async () => {
    const bare = visitedPlace({ address: null })
    vi.mocked(tripLogApi.resolvePlaces).mockResolvedValue({
      available: true,
      hasMore: false,
      trips: [{ id: 1, startPlace: null, endPlace: garage.address }],
    })

    expect(names(await mountOpen([bare]))).toEqual(['Dorpsstraat 1, Utrecht'])
    expect(tripLogApi.resolvePlaces).toHaveBeenCalledTimes(1)

    useUiSettingsStore(pinia).placeNamesEnabled = false
    expect(names(await mountOpen([bare]))).toEqual(['52.09070, 5.12150'])
    expect(tripLogApi.resolvePlaces).toHaveBeenCalledTimes(1)
  })
})
