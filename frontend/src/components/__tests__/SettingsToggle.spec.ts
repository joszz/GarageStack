import { afterEach, describe, it, expect } from 'vitest'
import { mount } from '@vue/test-utils'
import { removeVibrate, stubVibrate } from '@/utils/__tests__/vibrateStub'
import SettingsToggle from '../SettingsToggle.vue'

afterEach(removeVibrate)

describe('SettingsToggle', () => {
  it('reads its description with the switch', () => {
    const wrapper = mount(SettingsToggle, {
      props: { label: 'Info icons', desc: 'Adds a button to each card.', modelValue: true },
    })

    const id = wrapper.get('input').attributes('aria-describedby')
    expect(wrapper.get(`[id="${id}"]`).text()).toBe('Adds a button to each card.')
  })

  it('is felt as it is switched', async () => {
    const vibrate = stubVibrate()
    const wrapper = mount(SettingsToggle, { props: { label: 'Info icons', modelValue: true } })

    await wrapper.get('input').setValue(false)

    expect(wrapper.emitted('update:modelValue')).toEqual([[false]])
    expect(vibrate).toHaveBeenCalledOnce()
  })

  it('points at nothing without a description', () => {
    const wrapper = mount(SettingsToggle, { props: { label: 'Info icons', modelValue: true } })

    expect(wrapper.get('input').attributes('aria-describedby')).toBeUndefined()
  })
})
