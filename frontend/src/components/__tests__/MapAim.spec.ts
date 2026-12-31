import { afterEach, describe, expect, it } from 'vitest'
import { mount, type VueWrapper } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en'
import type { LeafletMap } from '@/utils/leaflet'
import MapAim from '../MapAim.vue'

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
let wrapper: VueWrapper | undefined

function mountAim() {
  const container = document.createElement('div')
  container.tabIndex = 0
  const zoomIn = document.createElement('button')
  container.append(zoomIn)
  document.body.append(container)
  const map = {
    getContainer: () => container,
    getCenter: () => ({ lat: 52.1, lng: 5.2 }),
  } as unknown as LeafletMap
  wrapper = mount(MapAim, {
    props: { map },
    global: { plugins: [i18n] },
    attachTo: document.body,
  })
  const press = async (key: string, target: HTMLElement = container) => {
    target.dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true }))
    await wrapper!.vm.$nextTick()
  }
  return { wrapper, container, zoomIn, press }
}

afterEach(() => {
  wrapper?.unmount()
  document.body.innerHTML = ''
})

describe('MapAim', () => {
  it('puts something at the middle of the map on Enter, and says so', async () => {
    const { wrapper, press } = mountAim()

    await press('ArrowLeft')
    expect(wrapper.get('.map-aim').isVisible()).toBe(true)
    await press('Enter')

    expect(wrapper.emitted('place')).toEqual([[52.1, 5.2]])
    expect(wrapper.get('[role="status"]').text()).toBe(en.common.mapAim.placed)
    await press('ArrowLeft')
    expect(wrapper.get('[role="status"]').text()).toBe('')
  })

  it('shows the cross before Enter does anything after a click on the map', async () => {
    const { wrapper, container, press } = mountAim()
    await press('ArrowLeft')
    container.dispatchEvent(new Event('pointerdown'))
    await wrapper.vm.$nextTick()
    expect(wrapper.get('.map-aim').isVisible()).toBe(false)

    await press('Enter')
    expect(wrapper.emitted('place')).toBeUndefined()
    await press('Enter')
    expect(wrapper.emitted('place')).toHaveLength(1)
  })

  it('leaves the keys of what is on the map alone', async () => {
    const { wrapper, zoomIn, press } = mountAim()

    await press('ArrowLeft')
    await press('Enter', zoomIn)

    expect(wrapper.emitted('place')).toBeUndefined()
  })

  it('tells the map how to be aimed, and lets go of it when it goes', async () => {
    const { wrapper, container, press } = mountAim()
    const hint = document.getElementById(container.getAttribute('aria-describedby')!)
    expect(hint?.textContent).toBe(en.common.mapAim.hint)

    await wrapper.setProps({ map: null })
    await press('ArrowLeft')
    await press('Enter')
    expect(wrapper.emitted('place')).toBeUndefined()
  })
})
