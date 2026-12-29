import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { enableAutoUnmount, flushPromises, mount, RouterLinkStub } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import { ApiError } from '@/services/apiCore'
import { worldApi, type WorldTripNews } from '@/services/worldApi'
import type { Vehicle } from '@/services/vehicleApi'
import { feat, town } from '@/services/__tests__/worldFixtures'
import { useVehicleStore } from '@/stores/vehicle'
import TripWorldNews from '../world/TripWorldNews.vue'

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
const VIN = 'FAKEVN00000000001'
const news = (over: Partial<WorldTripNews> = {}): WorldTripNews => ({
  newAreas: 0,
  newTowns: [],
  feats: [],
  placesPending: false,
  ...over,
})

enableAutoUnmount(afterEach)

async function mountNews() {
  useVehicleStore().vehicles = [{ id: 1, vin: VIN } as Vehicle]
  const wrapper = mount(TripWorldNews, {
    props: { tripId: 7 },
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true, RouterLink: RouterLinkStub } },
  })
  await flushPromises()
  return wrapper
}

beforeEach(() => setActivePinia(createPinia()))
afterEach(() => vi.restoreAllMocks())

describe('TripWorldNews', () => {
  it('shows the new town, the badge and the new ground', async () => {
    vi.spyOn(worldApi, 'tripNews').mockResolvedValue(
      news({
        newAreas: 12,
        newTowns: [town({ id: 2, name: 'Leiden', kind: 'passage' }), town()],
        feats: [feat()],
      }),
    )
    const wrapper = await mountNews()

    expect(wrapper.text()).toContain('First time in Delft.')
    expect(wrapper.text()).toContain('12 new areas on your map.')
    expect(wrapper.text()).toContain('Badge: Sea level.')
    // The town driven through makes way for the one visited.
    expect(wrapper.findAll('.town-stamp')).toHaveLength(1)
    expect(wrapper.findAll('.world-badge')).toHaveLength(1)
  })

  it('is not there for a trip along the usual roads, nor for one that cannot be read', async () => {
    const tripNews = vi.spyOn(worldApi, 'tripNews').mockResolvedValue(news())
    expect((await mountNews()).find('section').exists()).toBe(false)
    tripNews.mockRejectedValue(new ApiError(404, '/x'))
    expect((await mountNews()).find('section').exists()).toBe(false)
  })

  it('drops the answer for a trip that was left meanwhile', async () => {
    const answers: ((value: WorldTripNews) => void)[] = []
    vi.spyOn(worldApi, 'tripNews').mockImplementation(
      () => new Promise((resolve) => answers.push(resolve)),
    )
    const wrapper = await mountNews()
    await wrapper.setProps({ tripId: 8 })
    answers[1]!(news({ newAreas: 2 }))
    answers[0]!(news({ newAreas: 40 }))
    await flushPromises()
    expect(wrapper.text()).toContain('2 new areas')
    expect(wrapper.text()).not.toContain('40')
  })

  it('looks up the towns of this trip only, and shows them once found', async () => {
    vi.spyOn(worldApi, 'tripNews')
      .mockResolvedValueOnce(news({ newAreas: 1, placesPending: true }))
      .mockResolvedValue(news({ newAreas: 1, newTowns: [town()] }))
    const lookUp = vi
      .spyOn(worldApi, 'lookUp')
      .mockResolvedValue({ available: true, found: 1, pending: false })
    const wrapper = await mountNews()

    expect(lookUp).toHaveBeenCalledExactlyOnceWith(VIN, 7)
    expect(wrapper.text()).toContain('First time in Delft.')
    expect(wrapper.text()).toContain('1 new area on your map.')
  })
})
