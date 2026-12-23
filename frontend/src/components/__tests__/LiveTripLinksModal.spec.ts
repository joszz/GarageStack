import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { enableAutoUnmount, flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import LiveTripLinksModal from '../LiveTripLinksModal.vue'
import { useVehicleStore } from '@/stores/vehicle'
import { liveTripApi, type LiveTripLink } from '@/services/liveTripApi'
import type { Vehicle } from '@/services/vehicleApi'

enableAutoUnmount(afterEach)

const VIN = 'FAKEVN00000000001'
const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
const waiting: LiveTripLink = {
  id: 3,
  createdAt: '2026-12-22T17:00:00Z',
  expiresAt: '2026-12-22T19:00:00Z',
  state: 'waiting',
}

function mountModal() {
  useVehicleStore().vehicles = [{ id: 1, vin: VIN } as Vehicle]
  return mount(LiveTripLinksModal, {
    props: { open: true },
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true, Teleport: true } },
  })
}

const button = (wrapper: ReturnType<typeof mountModal>, text: string) =>
  wrapper.findAll('button').find((b) => b.text() === text)!

beforeEach(() => {
  setActivePinia(createPinia())
  vi.spyOn(liveTripApi, 'list').mockResolvedValue([waiting])
})

afterEach(() => {
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})

describe('LiveTripLinksModal', () => {
  it('lists the open links, and stops one', async () => {
    const stop = vi.spyOn(liveTripApi, 'stop').mockResolvedValue()
    const wrapper = mountModal()
    await flushPromises()

    expect(liveTripApi.list).toHaveBeenCalledWith(VIN)
    expect(wrapper.find('.live-links__row').text()).toContain(en.liveTrip.stateWaiting)

    await button(wrapper, en.liveTrip.stop).trigger('click')
    await flushPromises()
    expect(stop).toHaveBeenCalledWith(VIN, 3)
    expect(wrapper.find('.live-links__row').exists()).toBe(false)
  })

  it('makes a link for the hours chosen and shows its address to copy', async () => {
    const create = vi.spyOn(liveTripApi, 'create').mockResolvedValue({
      link: { ...waiting, id: 4 },
      token: 'tok123',
    })
    const writeText = vi.fn<(text: string) => Promise<void>>().mockResolvedValue()
    const wrapper = mountModal()
    await flushPromises()
    vi.stubGlobal('navigator', { clipboard: { writeText } })

    await wrapper.find('select').setValue('4')
    await button(wrapper, en.liveTrip.make).trigger('click')
    await flushPromises()

    expect(create).toHaveBeenCalledWith(VIN, 4)
    const address = (wrapper.find('.live-links__url').element as HTMLInputElement).value
    expect(address.endsWith('/live#tok123')).toBe(true)
    expect(wrapper.findAll('.live-links__row')).toHaveLength(2)

    await button(wrapper, en.liveTrip.copy).trigger('click')
    await flushPromises()
    expect(writeText).toHaveBeenCalledWith(address)
    expect(wrapper.text()).toContain(en.liveTrip.copied)
  })

  it('says why a link could not be made', async () => {
    vi.spyOn(liveTripApi, 'create').mockRejectedValue(new Error('nope'))
    const wrapper = mountModal()
    await flushPromises()
    await button(wrapper, en.liveTrip.make).trigger('click')
    await flushPromises()
    expect(wrapper.find('.error-state').exists()).toBe(true)
  })
})
