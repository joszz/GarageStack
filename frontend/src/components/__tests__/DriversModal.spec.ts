import { describe, it, expect, beforeEach, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import { createPinia, setActivePinia } from 'pinia'
import en from '@/locales/en.json'
import DriversModal from '../DriversModal.vue'
import { useDriversStore } from '@/stores/drivers'
import type { VehicleDriver } from '@/services/driversApi'

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

const sam: VehicleDriver = { id: 1, name: 'Sam', trackerIds: ['fake-tracker'] }

function mountModal() {
  return mount(DriversModal, {
    props: { open: false, vin: 'VIN1' },
    global: {
      plugins: [i18n],
      stubs: { FontAwesomeIcon: true, Teleport: true, Transition: false },
    },
  })
}

async function open(wrapper: ReturnType<typeof mountModal>) {
  await wrapper.setProps({ open: true })
  await flushPromises()
}

function button(wrapper: ReturnType<typeof mountModal>, text: string) {
  return wrapper.findAll('button').find((b) => b.text() === text)!
}

describe('DriversModal', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    const store = useDriversStore()
    vi.spyOn(store, 'fetchDrivers').mockResolvedValue()
    store.drivers = [sam]
    store.phones = [
      { trackerId: 'app:fakephone2', lastSeenAt: '2026-12-20T07:40:00Z' },
      { trackerId: 'fake-tracker', lastSeenAt: null },
    ]
  })

  it('lists the drivers with how many phones they carry', async () => {
    const wrapper = mountModal()
    await open(wrapper)

    expect(useDriversStore().fetchDrivers).toHaveBeenCalledWith('VIN1')
    expect(wrapper.find('.detail-list__item--link').text()).toContain('Sam')
    expect(wrapper.find('.detail-list__item--link').text()).toContain('1 phone')
  })

  it('says so when the drivers could not be loaded, not that there are none', async () => {
    const store = useDriversStore()
    store.drivers = []
    store.loadError = new Error('API error 500')
    const wrapper = mountModal()
    await open(wrapper)

    expect(wrapper.find('[role="alert"]').text()).not.toBe('')
    expect(wrapper.text()).not.toContain(en.drivers.empty)
    expect(button(wrapper, 'Add driver').attributes('disabled')).toBeDefined()
  })

  it('adds a driver with a trimmed name and the phones chosen, leaving out another driver phones', async () => {
    const store = useDriversStore()
    const save = vi
      .spyOn(store, 'saveDriver')
      .mockResolvedValue({ driver: { id: 2, name: 'Robin', trackerIds: [] }, relabelled: 3 })
    const wrapper = mountModal()
    await open(wrapper)

    await button(wrapper, 'Add driver').trigger('click')
    await wrapper.find('#driver-name').setValue('  Robin ')
    // Sam's tracker is not offered: one phone, the app's.
    expect(wrapper.findAll('[id^="driver-phone-"]')).toHaveLength(1)
    expect(wrapper.text()).toContain('Phone with the app (fakephon)')
    await wrapper.find('#driver-phone-0').setValue(true)
    await button(wrapper, 'Save driver').trigger('click')
    await flushPromises()

    expect(save).toHaveBeenCalledWith(
      'VIN1',
      { name: 'Robin', trackerIds: ['app:fakephone2'] },
      undefined,
    )
    expect(wrapper.find('[role="status"]').text()).toBe('Who drove was updated on 3 trips.')
  })

  it('edits a driver with their own phones switched on', async () => {
    const wrapper = mountModal()
    await open(wrapper)

    await wrapper.find('.detail-list__item--link').trigger('click')

    expect((wrapper.find('#driver-name').element as HTMLInputElement).value).toBe('Sam')
    const phones = wrapper.findAll<HTMLInputElement>('[id^="driver-phone-"]')
    expect(phones.map((p) => p.element.checked)).toEqual([false, true])
  })

  it('removes a driver only after it is confirmed', async () => {
    const store = useDriversStore()
    const remove = vi
      .spyOn(store, 'removeDriver')
      .mockResolvedValue({ driver: null, relabelled: 0 })
    const wrapper = mountModal()
    await open(wrapper)

    await wrapper.find('.detail-list__item--link').trigger('click')
    await button(wrapper, 'Remove').trigger('click')
    expect(remove).not.toHaveBeenCalled()
    await button(wrapper, 'Remove driver?').trigger('click')
    await flushPromises()

    expect(remove).toHaveBeenCalledWith('VIN1', 1)
    expect(wrapper.find('[role="status"]').text()).toBe('No trips changed.')
  })
})
