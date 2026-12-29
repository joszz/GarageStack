import { describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import DetailListSwitch from '../DetailListSwitch.vue'

function mountSwitch(modelValue: boolean | null) {
  return mount(DetailListSwitch, {
    props: { modelValue, icon: 'wind', label: 'Climate' },
    global: { stubs: { FontAwesomeIcon: true } },
  })
}

describe('DetailListSwitch', () => {
  it.each([
    { state: true, checked: true, next: false },
    { state: false, checked: false, next: true },
    // Not known yet: shows as off, and switching it turns it on.
    { state: null, checked: false, next: true },
  ])('shows $state as checked=$checked and switches to $next', async ({ state, checked, next }) => {
    const wrapper = mountSwitch(state)
    const input = wrapper.get<HTMLInputElement>('input[role="switch"]')
    expect(input.element.checked).toBe(checked)

    await input.trigger('change')

    expect(wrapper.emitted('update:modelValue')).toEqual([[next]])
  })
})
