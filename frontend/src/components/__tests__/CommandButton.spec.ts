import { describe, it, expect, afterEach, vi, beforeEach } from 'vitest'
import { mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en'
import CommandButton from '../CommandButton.vue'
import { resetConnection } from '@/composables/useConnection'
import { setBrowserOnline } from '@/composables/__tests__/connectionStub'

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

function mountButton(props: Record<string, unknown> = {}) {
  return mount(CommandButton, {
    props: { pending: false, sending: false, icon: 'car-rear', label: 'Open', ...props },
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
  })
}

afterEach(() => vi.useRealTimers())

describe('CommandButton', () => {
  it('sends at one tap', async () => {
    const wrapper = mountButton()

    await wrapper.get('button').trigger('click')

    expect(wrapper.emitted('click')).toHaveLength(1)
  })

  it('asks for a second tap when it has a confirm label', async () => {
    const wrapper = mountButton({ confirmLabel: 'Open?' })

    await wrapper.get('button').trigger('click')
    expect(wrapper.emitted('click')).toBeUndefined()
    expect(wrapper.get('button').text()).toBe('Open?')
    expect(wrapper.get('button').classes()).toContain('btn--armed')

    await wrapper.get('button').trigger('click')
    expect(wrapper.emitted('click')).toHaveLength(1)
    expect(wrapper.text()).toBe('Open')
  })

  it('forgets the first tap after a few seconds', async () => {
    vi.useFakeTimers()
    const wrapper = mountButton({ confirmLabel: 'Open?' })

    await wrapper.get('button').trigger('click', { detail: 1 })
    vi.advanceTimersByTime(4000)
    await wrapper.vm.$nextTick()
    expect(wrapper.text()).toBe('Open')

    await wrapper.get('button').trigger('click')
    expect(wrapper.emitted('click')).toBeUndefined()
  })

  it('forgets the first tap when focus moves on', async () => {
    const wrapper = mountButton({ confirmLabel: 'Open?' })

    await wrapper.get('button').trigger('click')
    await wrapper.get('button').trigger('blur')

    expect(wrapper.text()).toBe('Open')
  })

  // The line under it (CommandFeedback) says so: a longer label would push a neighbour away.
  it('keeps its label while pending', () => {
    const wrapper = mountButton({ pending: true })

    expect(wrapper.text()).toBe('Open')
    expect(wrapper.get('button').classes()).toContain('btn--pending')
    expect(wrapper.get('button').attributes('disabled')).toBeDefined()
  })
})

describe('CommandButton without the server', () => {
  beforeEach(() => setBrowserOnline(false))
  afterEach(() => {
    vi.restoreAllMocks()
    resetConnection()
  })

  it('is not offered: no command reaches the car', () => {
    expect(mountButton().find('button').exists()).toBe(false)
  })
})
