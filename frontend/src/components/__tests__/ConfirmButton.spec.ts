import { afterEach, describe, expect, it, vi } from 'vitest'
import { mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en'
import { removeVibrate, stubVibrate } from '@/utils/__tests__/vibrateStub'
import ConfirmButton from '../ConfirmButton.vue'

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
const mounted: ReturnType<typeof mount>[] = []

function mountButton(props: Record<string, unknown> = {}) {
  const wrapper = mount(ConfirmButton, {
    props: { label: 'Unlock', icon: 'lock-open', confirmLabel: 'Unlock?', ...props },
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
    attachTo: document.body,
  })
  mounted.push(wrapper)
  return wrapper
}

afterEach(() => {
  mounted.splice(0).forEach((w) => w.unmount())
  removeVibrate()
  vi.useRealTimers()
})

describe('ConfirmButton', () => {
  it('acts at one tap without a question', async () => {
    const wrapper = mountButton({ confirmLabel: undefined })

    await wrapper.get('button').trigger('click')

    expect(wrapper.emitted('confirm')).toHaveLength(1)
  })

  it('asks with its short question first, and acts at the second tap', async () => {
    const wrapper = mountButton()
    const button = wrapper.get('button')

    await button.trigger('click')
    expect(wrapper.emitted('confirm')).toBeUndefined()
    expect(button.text()).toBe('Unlock?')
    expect(button.classes()).toContain('btn--armed')
    expect(button.attributes('aria-label')).toBe('Unlock? Tap again to confirm.')

    await button.trigger('click')
    expect(wrapper.emitted('confirm')).toHaveLength(1)
    expect(button.text()).toBe('Unlock')
  })

  it('is felt when it asks, and not when it acts', async () => {
    const vibrate = stubVibrate()
    const button = mountButton().get('button')

    await button.trigger('click')
    expect(vibrate).toHaveBeenCalledOnce()
    await button.trigger('click')
    expect(vibrate).toHaveBeenCalledOnce()

    await mountButton({ confirmLabel: undefined }).get('button').trigger('click')
    expect(vibrate).toHaveBeenCalledOnce()
  })

  // The second click of a quick double tap counts 2: it is the same tap, not a second thought.
  it('takes a quick double tap for one tap', async () => {
    const wrapper = mountButton()
    const button = wrapper.get('button')

    await button.trigger('click', { detail: 1 })
    await button.trigger('click', { detail: 2 })
    expect(wrapper.emitted('confirm')).toBeUndefined()

    await button.trigger('click', { detail: 1 })
    expect(wrapper.emitted('confirm')).toHaveLength(1)
  })

  it('shows what going ahead brings about while it asks, and points to it', async () => {
    const wrapper = mountButton({ confirmHint: 'The old link stops working.' })
    expect(wrapper.find('.confirm-hint').exists()).toBe(false)

    await wrapper.get('button').trigger('click')

    const hint = wrapper.get('.confirm-hint')
    expect(hint.text()).toBe('The old link stops working.')
    expect(wrapper.get('button').attributes('aria-describedby')).toBe(hint.attributes('id'))
  })

  it('names itself as asked, at rest and while asking', async () => {
    const wrapper = mountButton({
      label: '',
      ariaLabel: 'Delete entry',
      confirmLabel: 'Delete?',
      confirmAriaLabel: 'Tap again to delete this entry',
    })
    const button = wrapper.get('button')
    expect(button.attributes('aria-label')).toBe('Delete entry')

    await button.trigger('click')
    expect(button.attributes('aria-label')).toBe('Tap again to delete this entry')
  })

  it('forgets the first tap after a few seconds', async () => {
    vi.useFakeTimers()
    const wrapper = mountButton()

    await wrapper.get('button').trigger('click', { detail: 1 })
    vi.advanceTimersByTime(4000)
    await wrapper.vm.$nextTick()

    expect(wrapper.get('button').text()).toBe('Unlock')
  })

  // A click from a key or a screen reader has no pointer's click count: reading the question out
  // takes longer than a tap does.
  it('waits longer for a key, and reads the question out', async () => {
    vi.useFakeTimers()
    const wrapper = mountButton()

    await wrapper.get('button').trigger('click', { detail: 0 })
    expect(wrapper.get('[role="status"]').text()).toBe('Unlock? Tap again to confirm.')
    vi.advanceTimersByTime(19_000)
    await wrapper.vm.$nextTick()
    expect(wrapper.get('button').text()).toBe('Unlock?')

    vi.advanceTimersByTime(1000)
    await wrapper.vm.$nextTick()
    expect(wrapper.get('button').text()).toBe('Unlock')
    expect(wrapper.get('[role="status"]').text()).toBe('')
  })

  it('does not take Enter held down for the second tap', () => {
    const button = mountButton().get('button').element
    const press = (repeat: boolean) => {
      const event = new KeyboardEvent('keydown', { key: 'Enter', repeat, cancelable: true })
      button.dispatchEvent(event)
      return event.defaultPrevented
    }

    expect(press(false)).toBe(false)
    expect(press(true)).toBe(true)
  })

  it('forgets the first tap when focus moves on', async () => {
    const wrapper = mountButton()

    await wrapper.get('button').trigger('click')
    await wrapper.get('button').trigger('blur')

    expect(wrapper.get('button').text()).toBe('Unlock')
  })

  // The car locked meanwhile, say: the first tap was for an unlock that no longer stands.
  it('forgets the first tap when its question changes', async () => {
    const wrapper = mountButton()

    await wrapper.get('button').trigger('click')
    await wrapper.setProps({ label: 'Lock', confirmLabel: undefined })

    expect(wrapper.get('button').classes()).not.toContain('btn--armed')
  })

  it('lets only one button in the app wait for its second tap', async () => {
    const first = mountButton()
    const second = mountButton({ label: 'Delete all', confirmLabel: 'Delete all?' })

    await first.get('button').trigger('click')
    await second.get('button').trigger('click')

    expect(first.get('button').text()).toBe('Unlock')
    expect(second.get('button').text()).toBe('Delete all?')
  })

  it('keeps the classes it is given', () => {
    const wrapper = mount(ConfirmButton, {
      props: { label: 'Stop' },
      attrs: { class: 'btn-sm btn-outline-secondary', disabled: true },
      global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
    })

    const button = wrapper.get('button')
    expect(button.classes()).toEqual(
      expect.arrayContaining(['btn', 'btn-sm', 'btn-outline-secondary']),
    )
    expect(button.attributes('disabled')).toBeDefined()
  })
})
