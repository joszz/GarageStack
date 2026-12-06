import { describe, it, expect, vi, beforeEach } from 'vitest'
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import type { TelemetrySnapshot, VehicleType } from '@/services/vehicleApi'
import type { FavouriteRoute } from '@/services/favouriteRoutesApi'
import { favouriteRoute, runSummary } from '@/services/__tests__/favouriteRouteFixtures'
import { useFavouriteRoutesStore } from '@/stores/favouriteRoutes'
import { useVehicleStore } from '@/stores/vehicle'
import { useUiSettingsStore } from '@/stores/settingsUi'
import FavouriteRoutesCard from '../FavouriteRoutesCard.vue'

const push = vi.hoisted(() => vi.fn<(to: unknown) => void>())
vi.mock('vue-router', () => ({ useRouter: () => ({ push }) }))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

const utrecht = favouriteRoute({
  id: 1,
  summary: runSummary({ runs: 3, typicalSeconds: 29 * 60, typicalDistanceKm: 40 }),
})
const haarlem = favouriteRoute({
  id: 2,
  name: 'Home to Haarlem',
  summary: runSummary({ runs: 2, typicalSeconds: 23 * 60, typicalDistanceKm: 30 }),
})

// Only the range readings the card asks about; the rest of a reading plays no part here.
function cardWith(
  routes: FavouriteRoute[],
  type: VehicleType = 'bev',
  range: Partial<TelemetrySnapshot> = {},
) {
  useFavouriteRoutesStore().routes = routes
  useUiSettingsStore().vehicleTypeOverride = type
  useVehicleStore().currentStatus = {
    electricRangeKm: null,
    fuelRangeKm: null,
    ...range,
  } as TelemetrySnapshot
  return mount(FavouriteRoutesCard, {
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
  }).get('.status-card')
}

describe('FavouriteRoutesCard', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    push.mockClear()
  })

  it('shows the route driven most, how long it usually takes and how far it is', () => {
    const card = cardWith([haarlem, utrecht])

    expect(card.get('.status-card__label').text()).toBe('Home to Utrecht')
    expect(card.get('.status-card__value').text()).toBe('29 min')
    // Without a range reading the note is the distance; the tooltip has it and the other routes.
    expect(card.get('.status-card__note').text()).toBe('40.0 km')
    expect(card.attributes('title')).toBe('Usually 40.0 km · Home to Haarlem: 23 min')
  })

  it('says whether the battery covers it, with the margin for a bad day', () => {
    const covers = cardWith([utrecht], 'bev', { electricRangeKm: 48 })
    expect(covers.get('.status-card__note').text()).toBe('Range covers it')
    expect(covers.classes()).toContain('status-card--success')

    setActivePinia(createPinia())
    const short = cardWith([utrecht], 'bev', { electricRangeKm: 47 })
    expect(short.get('.status-card__note').text()).toBe('Charge first')
    expect(short.classes()).toContain('status-card--warning')
  })

  it("opens the trip log on the route's runs, or as it was while there are no routes", async () => {
    await cardWith([utrecht]).trigger('click')
    expect(push).toHaveBeenLastCalledWith({ name: 'tripLog' })
    expect(useUiSettingsStore().tripLogRouteId).toBe(1)

    setActivePinia(createPinia())
    const empty = cardWith([])
    expect(empty.get('.status-card__value').text()).toBe(en.routes.card.none)
    expect(empty.get('.status-card__note').text()).toBe(en.routes.card.add)
    await empty.trigger('click')
    expect(push).toHaveBeenLastCalledWith({ name: 'tripLog' })
    expect(useUiSettingsStore().tripLogRouteId).toBeNull()
  })
})
