import { beforeEach, describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import UserAvatar from '../UserAvatar.vue'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { avatarColorFor } from '@/utils/avatar'

const i18n = createI18n({ legacy: false, locale: 'en', missingWarn: false, fallbackWarn: false })

function mountAvatar(name: string, large = false) {
  return mount(UserAvatar, {
    props: { name, large },
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
  })
}

beforeEach(() => {
  localStorage.clear()
  setActivePinia(createPinia())
})

describe('UserAvatar', () => {
  it("shows the name's initials in the name's own colour, hidden from screen readers", () => {
    const avatar = mountAvatar('Jane Doe').get('.user-avatar')

    expect(avatar.text()).toBe('JD')
    expect(avatar.classes()).toContain(`user-avatar--${avatarColorFor('Jane Doe')}`)
    expect(avatar.attributes('aria-hidden')).toBe('true')
  })

  it('takes the colour chosen in the settings', async () => {
    const wrapper = mountAvatar('Jane Doe')

    useUiSettingsStore().avatarColor = 'purple'
    await wrapper.vm.$nextTick()

    expect(wrapper.get('.user-avatar').classes()).toContain('user-avatar--purple')
  })

  it('shows the user icon for a name without a letter', () => {
    const wrapper = mountAvatar('🚗')

    expect(wrapper.find('font-awesome-icon-stub').attributes('icon')).toBe('user')
  })

  it('comes in a large size for the account dialog', () => {
    expect(mountAvatar('Jane', true).get('.user-avatar').classes()).toContain('user-avatar--large')
  })
})
