import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { enableAutoUnmount, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import { world } from '@/services/__tests__/worldFixtures'
import WorldMapCard from '../world/WorldMapCard.vue'

vi.mock('@vue-leaflet/vue-leaflet', () => ({
  LMap: defineComponent({ setup: () => () => h('div') }),
}))
vi.mock('@/composables/useBasemap', () => ({ useBasemap: () => undefined }))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
enableAutoUnmount(afterEach)

const mountCard = () =>
  mount(WorldMapCard, {
    props: { world: world() },
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
  })

beforeEach(() => {
  setActivePinia(createPinia())
  vi.useFakeTimers({ now: new Date(2026, 11, 20, 12) })
})
afterEach(() => vi.useRealTimers())

describe('WorldMapCard', () => {
  it('counts what was explored by the day the slider is at', async () => {
    const wrapper = mountCard()
    const count = () => wrapper.find('.world-map__count').text()
    expect(count()).toBe('2 areas explored')

    // 20 November to 20 December.
    const slider = wrapper.find<HTMLInputElement>('input[type="range"]')
    expect(slider.attributes('max')).toBe('30')
    await slider.setValue('5')
    expect(count()).toBe('1 area explored')
    expect(wrapper.find('.world-timeline').text()).toContain('Your world on 25 Nov 2026')
  })

  it('shows what is new this month', async () => {
    const wrapper = mountCard()
    await wrapper.findAll('.world-map__bar .toggle-chip')[1]!.trigger('click')
    expect(wrapper.find('.world-map__count').text()).toBe('1 new area this month')
    expect(wrapper.find('.world-key').text()).toContain('From before this month')
  })

  it('tells of this month as of today, wherever the slider was left', async () => {
    const wrapper = mountCard()
    await wrapper.find<HTMLInputElement>('input[type="range"]').setValue('5')
    await wrapper.findAll('.world-map__bar .toggle-chip')[1]!.trigger('click')
    expect(wrapper.find('.world-timeline').text()).toContain('Your world on 20 Dec 2026')

    // The same while it plays: the chip ends it.
    await wrapper.find('.world-timeline__play').trigger('click')
    await wrapper.findAll('.world-map__bar .toggle-chip')[1]!.trigger('click')
    await vi.advanceTimersByTimeAsync(1_000)
    expect(wrapper.find('.world-timeline').text()).toContain('Your world on 20 Dec 2026')
  })

  it('plays from the first day to today, and then follows today', async () => {
    const wrapper = mountCard()
    await wrapper.find('.world-timeline__play').trigger('click')
    expect(wrapper.find('.world-map__count').text()).toBe('1 area explored')
    await vi.advanceTimersByTimeAsync(10_000)
    expect(wrapper.find('.world-map__count').text()).toBe('2 areas explored')
    expect(wrapper.find('.world-timeline__play').attributes('aria-label')).toBe(
      'Watch your world grow',
    )
  })

  it('names the home ground only for a car that has one', async () => {
    const wrapper = mountCard()
    expect(wrapper.find('.world-key').text()).toContain('areas of about 1 km²')
    expect(wrapper.find('.world-key').text()).toContain('Your home ground')
    await wrapper.setProps({ world: world({ areas: [world().areas[1]!] }) })
    expect(wrapper.find('.world-key').text()).not.toContain('Your home ground')
  })
})
