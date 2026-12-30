import { describe, it, expect, beforeEach, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { flushPromises, mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import { createPinia, setActivePinia } from 'pinia'
import en from '@/locales/en.json'
import CommutePlacesModal from '../CommutePlacesModal.vue'
import { useCommutePlacesStore } from '@/stores/commutePlaces'
import { useUiSettingsStore } from '@/stores/settingsUi'
import type { CommutePlace, CommutePlaceChange } from '@/services/commutePlacesApi'

// The map itself is Leaflet's business; these stand-ins keep its props in reach.
vi.mock('@vue-leaflet/vue-leaflet', () => {
  const stub = (name: string, props: string[]) =>
    defineComponent({
      name,
      props,
      setup:
        (_, { slots }) =>
        () =>
          h('div', slots.default?.()),
    })
  return {
    LMap: stub('LMap', ['zoom', 'center']),
    LMarker: stub('LMarker', ['latLng', 'draggable']),
    LCircle: stub('LCircle', ['latLng', 'radius']),
  }
})
vi.mock('@/composables/useBasemap', () => ({ useBasemap: () => undefined }))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

const home: CommutePlace = {
  id: 1,
  kind: 'home',
  label: null,
  purpose: null,
  latitude: 52.0,
  longitude: 5.0,
  radiusMeters: 250,
  notify: false,
  plugInBelowPercent: null,
}

function mountModal(
  props: Partial<{
    pick: { latitude: number; longitude: number } | null
    fallbackCenter: [number, number] | null
  }> = {},
) {
  return mount(CommutePlacesModal, {
    props: { open: false, vin: 'VIN1', pick: null, fallbackCenter: null, ...props },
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

function kindChip(wrapper: ReturnType<typeof mountModal>, label: string) {
  return wrapper.findAll('.toggle-chip').find((b) => b.text() === label)!
}

describe('CommutePlacesModal', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
  })

  it('says so when the places could not be loaded, and asks for them again', async () => {
    const store = useCommutePlacesStore()
    store.loadError = new Error('API error 500')
    const fetchPlaces = vi.spyOn(store, 'fetchPlaces').mockResolvedValue()
    const wrapper = mountModal()
    await open(wrapper)

    expect(fetchPlaces).toHaveBeenCalledExactlyOnceWith('VIN1')
    expect(wrapper.find('[role="alert"]').text()).not.toBe('')
    expect(wrapper.text()).not.toContain(en.tripLog.places.empty)
    // There may be a home the list could not show, so nothing is added until it can.
    const add = wrapper.findAll('button').filter((b) => b.text().startsWith('Add '))
    expect(add.map((b) => b.attributes('disabled'))).toEqual(['', '', ''])

    store.loadError = null
    await wrapper.vm.$nextTick()
    expect(wrapper.text()).toContain(en.tripLog.places.empty)
    expect(add[0]!.attributes('disabled')).toBeUndefined()
  })

  it('opened from a trip end, starts a home at that end', async () => {
    const wrapper = mountModal({ pick: { latitude: 52.3, longitude: 4.9 } })
    await open(wrapper)

    expect(wrapper.findComponent({ name: 'LMarker' }).props('latLng')).toEqual([52.3, 4.9])
    expect(wrapper.find('[aria-pressed="true"]').text()).toBe('Home')
  })

  it('once home is set, a new place starts as work', async () => {
    useCommutePlacesStore().places = [home]
    const wrapper = mountModal({ pick: { latitude: 52.3, longitude: 4.9 } })
    await open(wrapper)

    expect(wrapper.find('[aria-pressed="true"]').text()).toBe('Work')
  })

  it('once home and work are set, a new place starts as another one', async () => {
    useCommutePlacesStore().places = [home, { ...home, id: 2, kind: 'work' }]
    const wrapper = mountModal({ pick: { latitude: 52.3, longitude: 4.9 } })
    await open(wrapper)

    expect(kindChip(wrapper, 'Other').attributes('aria-pressed')).toBe('true')
  })

  it('once home is set, offers no second home', async () => {
    useCommutePlacesStore().places = [home]
    const wrapper = mountModal()
    await open(wrapper)

    const buttons = wrapper.findAll('button').map((b) => b.text())
    expect(buttons).toContain('Add work')
    expect(buttons).not.toContain('Add home')

    await wrapper
      .findAll('button')
      .find((b) => b.text() === 'Add work')!
      .trigger('click')

    expect(kindChip(wrapper, 'Home').attributes('disabled')).toBeDefined()
    expect(wrapper.text()).toContain('This car already has a home.')
  })

  it('keeps home open to the place that is home', async () => {
    useCommutePlacesStore().places = [home]
    const wrapper = mountModal()
    await open(wrapper)

    await wrapper.find('.detail-list__item--link').trigger('click')

    expect(kindChip(wrapper, 'Home').attributes('disabled')).toBeUndefined()
    expect(wrapper.text()).not.toContain('This car already has a home.')
  })

  it('saves the place with a trimmed name and the radius, then says what changed', async () => {
    const store = useCommutePlacesStore()
    const change: CommutePlaceChange = { place: { ...home, id: 2 }, marked: 2, cleared: 0 }
    const save = vi.spyOn(store, 'savePlace').mockResolvedValue(change)
    const wrapper = mountModal({ pick: { latitude: 52.3, longitude: 4.9 } })
    await open(wrapper)

    await wrapper.find('#commute-place-label').setValue('  Home sweet home ')
    await wrapper
      .findAll('button')
      .find((b) => b.text() === 'Save')!
      .trigger('click')
    await flushPromises()

    expect(save).toHaveBeenCalledWith(
      'VIN1',
      {
        kind: 'home',
        label: 'Home sweet home',
        purpose: null,
        latitude: 52.3,
        longitude: 4.9,
        radiusMeters: 250,
        notify: false,
        plugInBelowPercent: null,
      },
      undefined,
    )
    expect(wrapper.emitted('changed')).toEqual([[change]])
    expect(wrapper.find('[role="status"]').text()).toBe('2 trips labelled automatically.')
  })

  it('saves a place that asks for arrival and departure notifications', async () => {
    const store = useCommutePlacesStore()
    const save = vi
      .spyOn(store, 'savePlace')
      .mockResolvedValue({ place: home, marked: 0, cleared: 0 })
    const wrapper = mountModal({ pick: { latitude: 52.3, longitude: 4.9 } })
    await open(wrapper)

    await wrapper.find('#commute-place-notify').setValue(true)
    await wrapper
      .findAll('button')
      .find((b) => b.text() === 'Save')!
      .trigger('click')
    await flushPromises()

    expect(save.mock.calls[0]![1]).toMatchObject({ notify: true })
  })

  it('saves a reminder to plug in below the level chosen, and off again', async () => {
    const store = useCommutePlacesStore()
    const save = vi
      .spyOn(store, 'savePlace')
      .mockResolvedValue({ place: home, marked: 0, cleared: 0 })
    store.places = [{ ...home, plugInBelowPercent: 40 }]
    const wrapper = mountModal()
    await open(wrapper)

    await wrapper.find('.detail-list__item--link').trigger('click')
    expect(wrapper.text()).toContain('40%')
    await wrapper.find('#commute-place-plug-in').setValue(false)
    await wrapper
      .findAll('button')
      .find((b) => b.text() === 'Save')!
      .trigger('click')
    await flushPromises()

    expect(save.mock.calls[0]![1]).toMatchObject({ plugInBelowPercent: null })
  })

  it('starts a reminder at half charge', async () => {
    const store = useCommutePlacesStore()
    const save = vi
      .spyOn(store, 'savePlace')
      .mockResolvedValue({ place: home, marked: 0, cleared: 0 })
    const wrapper = mountModal({ pick: { latitude: 52.3, longitude: 4.9 } })
    await open(wrapper)

    await wrapper.find('#commute-place-plug-in').setValue(true)
    await wrapper
      .findAll('button')
      .find((b) => b.text() === 'Save')!
      .trigger('click')
    await flushPromises()

    expect(save.mock.calls[0]![1]).toMatchObject({ plugInBelowPercent: 50 })
  })

  it('offers no reminder to plug in on a plain hybrid', async () => {
    useUiSettingsStore().vehicleTypeOverride = 'hev'
    const wrapper = mountModal({ pick: { latitude: 52.3, longitude: 4.9 } })
    await open(wrapper)

    expect(wrapper.find('#commute-place-plug-in').exists()).toBe(false)
  })

  it('marks the places that remind to plug in', async () => {
    const store = useCommutePlacesStore()
    store.places = [home, { ...home, id: 2, kind: 'work', plugInBelowPercent: 30 }]
    const wrapper = mountModal()
    await open(wrapper)

    expect(wrapper.findAll('.commute-places__plug-in')).toHaveLength(1)
  })

  it('marks the places that notify in the list', async () => {
    const store = useCommutePlacesStore()
    store.places = [home, { ...home, id: 2, kind: 'work', notify: true }]
    const wrapper = mountModal()
    await open(wrapper)

    expect(wrapper.findAll('.commute-places__notify')).toHaveLength(1)
  })

  it('removes a place only after it is confirmed', async () => {
    const store = useCommutePlacesStore()
    store.places = [home]
    const remove = vi
      .spyOn(store, 'removePlace')
      .mockResolvedValue({ place: null, marked: 0, cleared: 1 })
    const wrapper = mountModal()
    await open(wrapper)

    await wrapper.find('.detail-list__item--link').trigger('click')
    await wrapper
      .findAll('button')
      .find((b) => b.text() === 'Remove')!
      .trigger('click')
    expect(remove).not.toHaveBeenCalled()

    await wrapper
      .findAll('button')
      .find((b) => b.text() === 'Remove?')!
      .trigger('click')
    await flushPromises()

    expect(remove).toHaveBeenCalledWith('VIN1', 1)
    expect(wrapper.find('[role="status"]').text()).toBe('1 trip no longer labelled automatically.')
  })

  describe('another place', () => {
    const mum: CommutePlace = {
      id: 3,
      kind: 'other',
      label: "Mum's house",
      purpose: 'private',
      latitude: 52.2,
      longitude: 5.1,
      radiusMeters: 250,
      notify: false,
      plugInBelowPercent: null,
    }

    function button(wrapper: ReturnType<typeof mountModal>, label: string) {
      return wrapper.findAll('button').find((b) => b.text() === label)!
    }

    it('is added from the list, starting as private and needing a name', async () => {
      const wrapper = mountModal({ pick: null })
      await open(wrapper)

      await button(wrapper, 'Add place').trigger('click')

      expect(wrapper.find('[aria-pressed="true"]').text()).toBe('Other')
      expect(kindChip(wrapper, 'Private').attributes('aria-pressed')).toBe('true')
      expect(wrapper.text()).toContain('Give the place a name')
      expect(wrapper.find('label[for="commute-place-label"]').text()).toBe('Name')
      expect(button(wrapper, 'Save').attributes('disabled')).toBeDefined()

      await wrapper.find('#commute-place-label').setValue('   ')
      expect(button(wrapper, 'Save').attributes('disabled')).toBeDefined()

      await wrapper.find('#commute-place-label').setValue("Mum's house")
      expect(button(wrapper, 'Save').attributes('disabled')).toBeUndefined()
    })

    it('saves its name and the purpose chosen for it', async () => {
      const store = useCommutePlacesStore()
      const save = vi
        .spyOn(store, 'savePlace')
        .mockResolvedValue({ place: mum, marked: 4, cleared: 0 })
      const wrapper = mountModal({ pick: null, fallbackCenter: [52.2, 5.1] })
      await open(wrapper)

      await button(wrapper, 'Add place').trigger('click')
      await wrapper.find('#commute-place-label').setValue(" Mum's house ")
      await kindChip(wrapper, 'Business').trigger('click')
      await button(wrapper, 'Save').trigger('click')
      await flushPromises()

      expect(save).toHaveBeenCalledWith(
        'VIN1',
        {
          kind: 'other',
          label: "Mum's house",
          purpose: 'business',
          latitude: 52.2,
          longitude: 5.1,
          radiusMeters: 250,
          notify: false,
          plugInBelowPercent: null,
        },
        undefined,
      )
    })

    it('offers a purpose only while the place is another place', async () => {
      const store = useCommutePlacesStore()
      const save = vi
        .spyOn(store, 'savePlace')
        .mockResolvedValue({ place: home, marked: 0, cleared: 0 })
      const wrapper = mountModal({ pick: { latitude: 52.3, longitude: 4.9 } })
      await open(wrapper)

      const purposes = '[aria-label="Purpose of trips to and from here"]'
      expect(wrapper.find(purposes).exists()).toBe(false)

      await kindChip(wrapper, 'Other').trigger('click')
      expect(wrapper.find(purposes).exists()).toBe(true)

      await kindChip(wrapper, 'Home').trigger('click')
      expect(wrapper.find(purposes).exists()).toBe(false)

      await button(wrapper, 'Save').trigger('click')
      await flushPromises()
      expect(save.mock.calls[0]![1]).toMatchObject({ kind: 'home', purpose: null })
    })

    it('says in the list what its trips are for', async () => {
      useCommutePlacesStore().places = [home, mum]
      const wrapper = mountModal()
      await open(wrapper)

      const rows = wrapper.findAll('.detail-list__item--link').map((r) => r.text())
      expect(rows[0]).toContain('Trips ending within')
      expect(rows[1]).toContain("Mum's house")
      expect(rows[1]).toContain('Private, trips starting or ending within')
    })

    it('opens with its own purpose to edit', async () => {
      useCommutePlacesStore().places = [mum]
      const wrapper = mountModal()
      await open(wrapper)

      await wrapper.find('.detail-list__item--link').trigger('click')

      expect(kindChip(wrapper, 'Other').attributes('aria-pressed')).toBe('true')
      expect(kindChip(wrapper, 'Private').attributes('aria-pressed')).toBe('true')
      expect((wrapper.find('#commute-place-label').element as HTMLInputElement).value).toBe(
        "Mum's house",
      )
    })
  })
})
