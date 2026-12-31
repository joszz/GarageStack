import { describe, it, expect, vi } from 'vitest'
import { defineComponent, h, nextTick, ref } from 'vue'
import { mount } from '@vue/test-utils'
import { useEscapeKey } from '../useEscapeKey'

function mountWith(isOpen: () => boolean, onEscape: () => void) {
  return mount(
    defineComponent({
      setup() {
        useEscapeKey(isOpen, onEscape)
        return () => h('div')
      },
    }),
  )
}

function pressKey(key: string) {
  document.dispatchEvent(new KeyboardEvent('keydown', { key }))
}

describe('useEscapeKey', () => {
  it('closes an open dialog on Escape, and only on Escape', () => {
    const onEscape = vi.fn<() => void>()
    const wrapper = mountWith(() => true, onEscape)

    pressKey('Enter')
    pressKey('Escape')

    expect(onEscape).toHaveBeenCalledOnce()
    wrapper.unmount()
  })

  it('leaves a closed dialog alone', () => {
    const onEscape = vi.fn<() => void>()
    const wrapper = mountWith(() => false, onEscape)

    pressKey('Escape')

    expect(onEscape).not.toHaveBeenCalled()
    wrapper.unmount()
  })

  // The mobile menu open, and the notification panel opened from it: one press, one layer.
  it('closes only the newest open layer per press', async () => {
    const menuOpen = ref(true)
    const panelOpen = ref(false)
    const menu = mountWith(
      () => menuOpen.value,
      () => (menuOpen.value = false),
    )
    const panel = mountWith(
      () => panelOpen.value,
      () => (panelOpen.value = false),
    )
    panelOpen.value = true
    await nextTick()

    pressKey('Escape')
    await nextTick()
    expect(panelOpen.value).toBe(false)
    expect(menuOpen.value).toBe(true)

    pressKey('Escape')
    await nextTick()
    expect(menuOpen.value).toBe(false)

    menu.unmount()
    panel.unmount()
  })

  // The list's own field closes it on the way up, before the press gets to the document.
  it('leaves the press to a list that is dropped down inside it', () => {
    const onEscape = vi.fn<() => void>()
    const wrapper = mountWith(() => true, onEscape)
    const field = document.createElement('input')
    field.setAttribute('role', 'combobox')
    field.setAttribute('aria-expanded', 'true')
    field.addEventListener('keydown', () => field.setAttribute('aria-expanded', 'false'))
    document.body.append(field)
    const press = () =>
      field.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }))

    press()
    expect(onEscape).not.toHaveBeenCalled()
    press()
    expect(onEscape).toHaveBeenCalledOnce()

    field.remove()
    wrapper.unmount()
  })

  it('stops listening once the component is gone', () => {
    const onEscape = vi.fn<() => void>()
    mountWith(() => true, onEscape).unmount()

    pressKey('Escape')

    expect(onEscape).not.toHaveBeenCalled()
  })
})
