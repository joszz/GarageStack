import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en'
import { useFireworksStore } from '@/stores/fireworks'
import FireworksButton from '../FireworksButton.vue'

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

describe('FireworksButton', () => {
  beforeEach(() => {
    vi.useFakeTimers()
    setActivePinia(createPinia())
  })
  afterEach(() => vi.useRealTimers())

  it.each([
    [new Date(2026, 6, 1), 'Set off fireworks'],
    [new Date(2026, 11, 14, 10), '2027 in 18 days: Set off fireworks'],
    [new Date(2026, 11, 31, 21, 14, 3), '2027 in 2:45:57: Set off fireworks'],
    [new Date(2027, 0, 1, 12), 'Happy 2027!: Set off fireworks'],
  ])('at %s says "%s"', (now, text) => {
    vi.setSystemTime(now)
    const wrapper = mount(FireworksButton, {
      global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
    })
    expect(wrapper.text()).toBe(text)
    wrapper.unmount()
  })

  it('sets them off', async () => {
    const wrapper = mount(FireworksButton, {
      global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
    })
    await wrapper.get('button').trigger('click')
    expect(useFireworksStore().requests).toBe(1)
    wrapper.unmount()
  })
})
