import { beforeEach, describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import { nextTick } from 'vue'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { BUNDLED_THEMES } from '@/themes/bundled'
import ThemePicker from '../ThemePicker.vue'

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
const mountPicker = () => mount(ThemePicker, { global: { plugins: [i18n] } })
const example = BUNDLED_THEMES.find((theme) => theme.id === 'racing-green')!

describe('ThemePicker', () => {
  beforeEach(() => {
    localStorage.clear()
    setActivePinia(createPinia())
  })

  it('offers the built-in choices first, then every colour theme by its own name', () => {
    const names = mountPicker()
      .findAll('button')
      .map((button) => button.text())

    expect(names).toEqual(['System', 'Light', 'Dark', ...BUNDLED_THEMES.map((theme) => theme.name)])
  })

  it('draws each theme in its own colours, on the theme it builds on', () => {
    const preview = mountPicker()
      .findAll('.theme-choice')
      .find((choice) => choice.text() === example.name)!
      .get<HTMLElement>('.theme-preview')

    expect(preview.attributes('data-theme')).toBe(example.base)
    expect(preview.element.style.getPropertyValue('--color-bg')).toBe(example.tokens['--color-bg'])
  })

  it('puts the chosen theme on the page, and back', async () => {
    const wrapper = mountPicker()
    const settings = useUiSettingsStore()
    const choose = async (name: string) => {
      await wrapper
        .findAll('button')
        .find((button) => button.text() === name)!
        .trigger('click')
      await nextTick()
    }
    const background = () => document.documentElement.style.getPropertyValue('--color-bg')

    await choose(example.name)
    expect(settings.theme).toBe('racing-green')
    expect(settings.effectiveTheme).toBe('dark')
    expect(background()).toBe(example.tokens['--color-bg'])
    expect(wrapper.get('[aria-pressed="true"]').text()).toBe(example.name)

    await choose('Light')
    expect(background()).toBe('')
    expect(document.documentElement.dataset.theme).toBe('light')
  })

  it('lets a theme with an effect stand still, on this device', async () => {
    const wrapper = mountPicker()
    const settings = useUiSettingsStore()
    expect(wrapper.find('input[type="checkbox"]').exists()).toBe(false)

    settings.theme = 'new-year'
    await nextTick()
    const toggle = wrapper.get<HTMLInputElement>('input[type="checkbox"]')
    expect(toggle.element.checked).toBe(true)
    expect(document.documentElement.dataset.themeEffect).toBe('fireworks')

    await toggle.setValue(false)
    expect(settings.themeEffects).toBe(false)

    settings.theme = 'dark'
    await nextTick()
    expect(document.documentElement.dataset.themeEffect).toBeUndefined()
  })
})
