import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h, onMounted, ref } from 'vue'
import { enableAutoUnmount, flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia, type Pinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import type { TelemetrySnapshot, Trip, Vehicle } from '@/services/vehicleApi'
import type { Place } from '@/services/mapApi'
import { useVehicleStore } from '@/stores/vehicle'
import LocationMapWidget from '../LocationMapWidget.vue'

const push = vi.fn<(to: { name: string; query?: Record<string, string> }) => void>()
vi.mock('vue-router', () => ({ useRouter: () => ({ push }) }))

// The map the LMap stub hands to the card as ready, for a test that looks at the framing.
const leaflet = vi.hoisted(() => ({ map: null as unknown }))
vi.mock('@vue-leaflet/vue-leaflet', () => {
  const container = defineComponent({
    setup:
      (_, { slots }) =>
      () =>
        h('div', slots.default?.()),
  })
  const map = defineComponent({
    emits: ['ready'],
    setup(_, { slots, emit }) {
      onMounted(() => {
        if (leaflet.map) emit('ready', leaflet.map)
      })
      return () => h('div', slots.default?.())
    },
  })
  return { LMap: map, LMarker: container }
})
vi.mock('@/composables/useBasemap', () => ({ useBasemap: () => undefined }))

const requestPlaces = vi.fn<(points: { lat: number; lng: number }[], precision: string) => void>()
// The address the lookup has found, or whether it is still looking, for the tests on the header.
const geocode = vi.hoisted(() => ({ place: null as Place | null, resolving: false }))
vi.mock('@/composables/useReverseGeocode', () => ({
  useReverseGeocode: () => ({
    requestPlaces,
    placeFor: () => geocode.place,
    placeNamesEnabled: ref(geocode.resolving),
    placesResolving: ref(geocode.resolving),
  }),
}))

enableAutoUnmount(afterEach)

const car = { id: 1, vin: 'FAKEVN00000000001', model: 'MG' } as Vehicle
const status = {
  vehicleId: 1,
  latitude: 52.09,
  longitude: 5.12,
  currentJourneyDistance: 0,
  speed: 0,
  engineRunning: false,
  lastVehicleStateAt: null,
} as TelemetrySnapshot

let pinia: Pinia

function mountWidget() {
  const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
  return mount(LocationMapWidget, {
    global: {
      plugins: [pinia, i18n],
      stubs: {
        FontAwesomeIcon: true,
        Teleport: true,
        CardInfoWrap: { template: '<div><slot /></div>' },
      },
    },
  })
}

describe('LocationMapWidget', () => {
  beforeEach(() => {
    pinia = createPinia()
    setActivePinia(pinia)
    const store = useVehicleStore(pinia)
    store.vehicles = [car]
    store.currentStatus = status
    geocode.place = null
    geocode.resolving = false
    vi.clearAllMocks()
  })

  it("puts the address on the title's row, so the map gets the room a line of its own took", () => {
    geocode.place = {
      road: 'Teststraat',
      houseNumber: '1',
      city: 'Gouda',
      postcode: null,
      countryCode: 'nl',
      displayName: null,
    }

    const header = mountWidget().get('.location-map-card__header')

    expect(header.get('.card-title').text()).toBe(en.vehicle.location)
    const address = header.get('.location-map-card__address')
    expect(address.text()).toBe('Teststraat 1, Gouda')
    // Cut short when it does not fit, so its full text is in the tooltip.
    expect(address.attributes('title')).toBe('Teststraat 1, Gouda')
  })

  it("shows the address being looked up on the title's row too", () => {
    geocode.resolving = true

    const pending = mountWidget().get(
      '.location-map-card__header .location-map-card__address--pending',
    )

    expect(pending.get('[role="status"]').attributes('aria-label')).toBe(en.vehicle.locatingAddress)
  })

  it('keeps the preview and expand button opening the full map independently of directions', async () => {
    const wrapper = mountWidget()
    expect(wrapper.find('.location-directions').exists()).toBe(false)
    await wrapper.get('.location-map-card__directions').trigger('click')
    expect(wrapper.get('[role="dialog"]').attributes('aria-label')).toBe(en.directions.open)
    const osm = wrapper.get('.location-directions__primary')
    expect(new URL(osm.attributes('href')!).searchParams.get('to')).toBe('52.090000,5.120000')

    expect(push).not.toHaveBeenCalled()
    await wrapper.get('.dialog-close').trigger('click')
    expect(wrapper.find('[role="dialog"]').exists()).toBe(false)
    await wrapper.get('.location-map-card__map').trigger('click')
    await wrapper.get('.location-map-card__expand').trigger('click')
    expect(push).toHaveBeenCalledTimes(2)
    expect(push).toHaveBeenNthCalledWith(1, { name: 'map' })
    expect(push).toHaveBeenNthCalledWith(2, { name: 'map' })
  })

  it('does not expose a previous vehicle destination while the selected vehicle changes', async () => {
    const wrapper = mountWidget()
    await wrapper.get('.location-map-card__directions').trigger('click')
    const store = useVehicleStore(pinia)
    store.vehicles = [{ ...car, id: 2, vin: 'FAKEVN00000000002' }]
    await flushPromises()

    expect(wrapper.get('.location-map-card__empty').text()).toContain(
      en.vehicle.locationUnavailable,
    )
    expect(wrapper.get('.location-directions button').attributes('disabled')).toBeDefined()
    expect(wrapper.find('.location-directions a').exists()).toBe(false)

    store.currentStatus = { ...status, vehicleId: 2, latitude: 51, longitude: 4 }
    await flushPromises()
    expect(
      new URL(wrapper.get('.location-directions__primary').attributes('href')!).searchParams.get(
        'to',
      ),
    ).toBe('51.000000,4.000000')
  })

  it('disables directions while a trip appears active even if the latest trip is not loaded', async () => {
    const wrapper = mountWidget()
    await wrapper.get('.location-map-card__directions').trigger('click')
    const store = useVehicleStore(pinia)
    requestPlaces.mockClear()
    store.currentStatus = { ...status, currentJourneyDistance: 4 }
    await flushPromises()

    expect(wrapper.text()).toContain(en.directions.moving)
    expect(wrapper.get('.location-directions button').attributes('disabled')).toBeDefined()
    expect(wrapper.find('.location-directions a').exists()).toBe(false)
    expect(requestPlaces).not.toHaveBeenCalled()
  })

  it('shows unavailable for invalid coordinates but accepts zero coordinates', async () => {
    const wrapper = mountWidget()
    await wrapper.get('.location-map-card__directions').trigger('click')
    const store = useVehicleStore(pinia)
    store.currentStatus = { ...status, latitude: NaN }
    await flushPromises()
    expect(wrapper.find('.location-directions a').exists()).toBe(false)

    store.currentStatus = { ...status, latitude: 0, longitude: 0 }
    await flushPromises()
    expect(
      new URL(wrapper.get('.location-directions__primary').attributes('href')!).searchParams.get(
        'to',
      ),
    ).toBe('0.000000,0.000000')
  })

  describe('framing', () => {
    function fakeMap() {
      return {
        setView: vi.fn<(center: [number, number], zoom: number) => void>(),
        fitBounds: vi.fn<() => void>(),
        invalidateSize: vi.fn<() => void>(),
        addLayer: vi.fn<() => void>(),
        removeLayer: vi.fn<() => void>(),
        hasLayer: () => false,
      }
    }

    beforeEach(() => {
      // jsdom has none; the card watches its size with one.
      vi.stubGlobal(
        'ResizeObserver',
        class {
          observe() {}
          disconnect() {}
        },
      )
    })

    afterEach(() => {
      leaflet.map = null
      vi.unstubAllGlobals()
    })

    // The copy saved for offline use keeps the newest trip without its fixes. Framing the car
    // alone zoomed in past the street view the card shows parked, whose tiles the worker keeps.
    it('shows the street view for a trip under way that has no fixes', async () => {
      const map = fakeMap()
      leaflet.map = map
      const store = useVehicleStore(pinia)
      store.currentStatus = { ...status, currentJourneyDistance: 4.2, engineRunning: true }
      store.latestTrip = { id: 3, points: [] } as unknown as Trip

      mountWidget()
      await flushPromises()
      await new Promise((resolve) => requestAnimationFrame(resolve))

      expect(map.setView).toHaveBeenLastCalledWith([52.09, 5.12], 14, { animate: false })
      expect(map.fitBounds).not.toHaveBeenCalled()
    })
  })
})
