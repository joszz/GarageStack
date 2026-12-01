import { describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import UserAvatar from '../UserAvatar.vue'

const i18n = createI18n({ legacy: false, locale: 'en', missingWarn: false, fallbackWarn: false })

function mountAvatar(name: string, large = false) {
  return mount(UserAvatar, {
    props: { name, large },
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
  })
}

describe('UserAvatar', () => {
  it("shows the name's initials, hidden from screen readers", () => {
    const avatar = mountAvatar('Jane Doe').get('.user-avatar')

    expect(avatar.text()).toBe('JD')
    expect(avatar.attributes('aria-hidden')).toBe('true')
  })

  it('shows the user icon for a name without a letter', () => {
    const wrapper = mountAvatar('🚗')

    expect(wrapper.find('font-awesome-icon-stub').attributes('icon')).toBe('user')
  })

  it('comes in a large size for the account dialog', () => {
    expect(mountAvatar('Jane', true).get('.user-avatar').classes()).toContain('user-avatar--large')
  })
})
