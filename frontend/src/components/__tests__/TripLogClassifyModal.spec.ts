import { describe, it, expect } from 'vitest'
import { mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import TripLogClassifyModal from '../TripLogClassifyModal.vue'
import { InlineTeleport } from '@/__tests__/inlineTeleport'

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

function mountModal(props: { open: boolean; trips: number; distance: string; busy: boolean }) {
  return mount(TripLogClassifyModal, {
    props,
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true, teleport: InlineTeleport } },
  })
}

describe('TripLogClassifyModal', () => {
  it('says how many trips have no purpose and offers each purpose', async () => {
    const wrapper = mountModal({ open: true, trips: 1, distance: '42.5 km', busy: false })

    expect(wrapper.text()).toContain('1 trip (42.5 km) has no purpose yet. Mark it as:')
    const buttons = wrapper.findAll('.trip-log-classify button')
    expect(buttons.map((b) => b.text())).toEqual(['Business', 'Commute', 'Private'])

    await buttons[2]!.trigger('click')
    expect(wrapper.emitted('classify')).toEqual([['private']])
  })

  it('holds the buttons while a purpose is being saved', () => {
    const wrapper = mountModal({ open: true, trips: 3, distance: '9.0 km', busy: true })

    expect(
      wrapper
        .findAll('.trip-log-classify button')
        .every((b) => b.attributes('disabled') !== undefined),
    ).toBe(true)
  })

  it('shows nothing while closed', () => {
    const wrapper = mountModal({ open: false, trips: 3, distance: '9.0 km', busy: false })

    expect(wrapper.find('[role="dialog"]').exists()).toBe(false)
  })
})
