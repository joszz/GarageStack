import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import { createMemoryHistory, createRouter } from 'vue-router'
import en from '@/locales/en.json'
import LiveTripView from '../LiveTripView.vue'
import { liveTripApi, type LiveTrip } from '@/services/liveTripApi'

// The map draws on a canvas jsdom has none of; what the page says is what counts here.
vi.mock('@vue-leaflet/vue-leaflet', () => ({
  LMap: { name: 'LMap', template: '<div class="map-stub" />' },
}))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

async function mountView(hash = '#secret') {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/live', component: LiveTripView }],
  })
  await router.push(`/live${hash}`)
  const wrapper = mount(LiveTripView, {
    global: { plugins: [i18n, router], stubs: { FontAwesomeIcon: true } },
  })
  await flushPromises()
  return wrapper
}

const base: LiveTrip = {
  state: 'waiting',
  expiresAt: '2026-12-22T20:00:00Z',
  position: null,
  trail: [],
}

beforeEach(() => {
  setActivePinia(createPinia())
})

afterEach(() => {
  vi.restoreAllMocks()
})

describe('LiveTripView', () => {
  it('reads the token from after the # and says the drive has not started', async () => {
    const read = vi.spyOn(liveTripApi, 'read').mockResolvedValue(base)
    const wrapper = await mountView()

    expect(read).toHaveBeenCalledWith('secret')
    expect(wrapper.find('[role="status"]').text()).toBe(en.liveTrip.waiting)
    expect(wrapper.find('.map-stub').exists()).toBe(false)
  })

  it('has a main landmark and a heading, as the pages of the app do', async () => {
    vi.spyOn(liveTripApi, 'read').mockResolvedValue(base)

    expect((await mountView()).find('main [role=heading]').text()).toBe(en.liveTrip.title)
  })

  it('shows the car on the map while it drives', async () => {
    vi.spyOn(liveTripApi, 'read').mockResolvedValue({
      ...base,
      state: 'driving',
      position: {
        latitude: 52,
        longitude: 5,
        speedKmh: 88,
        heading: 0,
        recordedAt: '2026-12-22T18:00:00Z',
      },
    })
    const wrapper = await mountView()

    expect(wrapper.find('.map-stub').exists()).toBe(true)
    expect(wrapper.find('[role="status"]').text()).toContain('88')
  })

  it('says when the drive has ended, and when a link is unknown', async () => {
    vi.spyOn(liveTripApi, 'read').mockResolvedValue({ ...base, state: 'ended' })
    expect((await mountView()).find('[role="status"]').text()).toBe(en.liveTrip.ended)

    expect((await mountView('')).find('[role="status"]').text()).toBe(en.liveTrip.unknown)
  })
})
