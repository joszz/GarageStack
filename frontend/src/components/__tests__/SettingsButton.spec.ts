import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { enableAutoUnmount, flushPromises, mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import SettingsButton from '../SettingsButton.vue'
import { useSettingsDialog } from '@/composables/useSettingsDialog'

// Every value the modal's `open` prop takes, from its first render on.
const modalOpenHistory = vi.hoisted(() => [] as boolean[])

vi.mock('../settings/SettingsModal.vue', async () => {
  const { defineComponent, watch } = await import('vue')
  return {
    default: defineComponent({
      name: 'SettingsModal',
      props: {
        open: { type: Boolean, required: true },
        initialTab: { type: String, default: null },
      },
      emits: ['close'],
      setup(props) {
        watch(
          () => props.open,
          (open) => modalOpenHistory.push(open),
          { immediate: true },
        )
        return () => null
      },
    }),
  }
})

// Every button left mounted would answer the shared dialog state as well.
enableAutoUnmount(afterEach)

const i18n = createI18n({ legacy: false, locale: 'en', missingWarn: false, fallbackWarn: false })

function mountButton() {
  return mount(SettingsButton, {
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
  })
}

describe('SettingsButton', () => {
  beforeEach(() => {
    modalOpenHistory.length = 0
  })

  // The dialog's state is the app's, shared between tests as between components.
  afterEach(() => {
    useSettingsDialog().close()
  })

  it('is one of the menu buttons', () => {
    const button = mountButton().get('button')
    expect(button.classes()).toEqual(['sidebar-action', 'sidebar-settings-btn'])
    expect(button.text()).toBe('settings.title')
  })

  it('loads the settings modal on first use and opens it after mounting it closed', async () => {
    const wrapper = mountButton()
    expect(wrapper.findComponent({ name: 'SettingsModal' }).exists()).toBe(false)

    await wrapper.get('button').trigger('click')
    await flushPromises()

    // Closed first, then open: arriving already open would skip the entrance transition.
    expect(modalOpenHistory).toEqual([false, true])
    expect(wrapper.findComponent({ name: 'SettingsModal' }).props('open')).toBe(true)
  })

  it('closes the modal when it asks to', async () => {
    const wrapper = mountButton()
    await wrapper.get('button').trigger('click')
    await flushPromises()

    wrapper.findComponent({ name: 'SettingsModal' }).vm.$emit('close')
    await flushPromises()

    expect(wrapper.findComponent({ name: 'SettingsModal' }).props('open')).toBe(false)
  })

  it('opens on the tab asked for from elsewhere, and on the first one from the button', async () => {
    const wrapper = mountButton()

    useSettingsDialog().open('data')
    await flushPromises()

    const modal = wrapper.findComponent({ name: 'SettingsModal' })
    expect(modalOpenHistory).toEqual([false, true])
    expect(modal.props('initialTab')).toBe('data')

    modal.vm.$emit('close')
    await wrapper.get('button').trigger('click')
    await flushPromises()

    expect(modal.props('open')).toBe(true)
    expect(modal.props('initialTab')).toBeNull()
  })
})
