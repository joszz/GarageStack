import { beforeEach, describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia, type Pinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { avatarColorFor, avatarPaint } from '@/utils/avatar'
import AvatarColorPicker from '../AvatarColorPicker.vue'

let pinia: Pinia

beforeEach(() => {
  localStorage.clear()
  pinia = createPinia()
  setActivePinia(pinia)
})

function render() {
  const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
  return mount(AvatarColorPicker, {
    props: { name: 'Jane Doe' },
    global: { plugins: [pinia, i18n], stubs: { FontAwesomeIcon: true } },
  })
}

const swatch = (wrapper: ReturnType<typeof render>, name: string) =>
  wrapper.get(`button[aria-label="${name}"]`)

const own = avatarPaint(avatarColorFor('Jane Doe'))

describe('AvatarColorPicker', () => {
  it("offers automatic, the palette and the user's own colour, as the car's colour does", () => {
    const wrapper = render()

    expect(wrapper.findAll('button.car-color-swatch')).toHaveLength(9)
    expect(swatch(wrapper, 'Automatic').attributes('aria-pressed')).toBe('true')
    // Automatic shows the colour the name gives.
    expect(swatch(wrapper, 'Automatic').attributes('style')).toContain(`--swatch-p: ${own}`)
  })

  it('keeps a palette colour chosen', async () => {
    const wrapper = render()

    await swatch(wrapper, 'Teal').trigger('click')

    expect(useUiSettingsStore(pinia).avatarColor).toBe('teal')
    expect(swatch(wrapper, 'Teal').attributes('aria-pressed')).toBe('true')
  })

  it('shows the colour well only for its own colour, starting from the colour on screen', async () => {
    const wrapper = render()
    expect(wrapper.find('input[type=color]').exists()).toBe(false)
    expect(swatch(wrapper, 'Your own colour').classes()).toContain('car-color-swatch--unset')

    await swatch(wrapper, 'Your own colour').trigger('click')

    const input = wrapper.get<HTMLInputElement>('input[type=color]')
    expect(input.element.value).toBe(own)
    expect(wrapper.find('.car-color-custom .user-avatar--large').exists()).toBe(true)
    expect(swatch(wrapper, 'Your own colour').classes()).not.toContain('car-color-swatch--unset')

    await swatch(wrapper, 'Blue').trigger('click')
    expect(wrapper.find('input[type=color]').exists()).toBe(false)
  })

  it('paints the avatar in the colour picked', async () => {
    const wrapper = render()
    await swatch(wrapper, 'Your own colour').trigger('click')

    await wrapper.get('input[type=color]').setValue('#ffcc00')

    const settings = useUiSettingsStore(pinia)
    expect(settings.avatarColor).toBe('custom')
    expect(settings.avatarCustomColor).toBe('#ffcc00')
    expect(swatch(wrapper, 'Your own colour').attributes('style')).toContain('--swatch-p: #ffcc00')
  })
})
