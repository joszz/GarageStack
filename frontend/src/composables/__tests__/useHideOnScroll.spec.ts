import { describe, it, expect, vi } from 'vitest'
import { defineComponent, h, nextTick, ref } from 'vue'
import { mount } from '@vue/test-utils'
import { HIDE_ON_SCROLL_STEP, HIDE_ON_SCROLL_TOP, useHideOnScroll } from '../useHideOnScroll'

// A page 2000px tall in a window 600px high: it scrolls from 0 to 1400.
function page() {
  const element = document.createElement('div')
  Object.defineProperty(element, 'clientHeight', { value: 600 })
  Object.defineProperty(element, 'scrollHeight', { value: 2000 })
  return element
}

function mountWith(element: HTMLElement | null, enabled = ref(true)) {
  const scroller = ref(element)
  let hidden: ReturnType<typeof useHideOnScroll> | undefined
  const wrapper = mount(
    defineComponent({
      setup() {
        hidden = useHideOnScroll(scroller, () => enabled.value)
        return () => h('div')
      },
    }),
  )
  return { hidden: hidden!, scroller, enabled, wrapper }
}

function scrollTo(element: HTMLElement, top: number) {
  element.scrollTop = top
  element.dispatchEvent(new Event('scroll'))
}

describe('useHideOnScroll', () => {
  it('hides while the page is scrolled down, and shows again on a scroll up', () => {
    const element = page()
    const { hidden } = mountWith(element)

    scrollTo(element, 300)
    expect(hidden.value).toBe(true)

    scrollTo(element, 250)
    expect(hidden.value).toBe(false)
  })

  // A finger resting on the glass moves the page a pixel or two either way.
  it('ignores a step smaller than its threshold', () => {
    const element = page()
    const { hidden } = mountWith(element)
    scrollTo(element, 300)

    scrollTo(element, 300 - (HIDE_ON_SCROLL_STEP - 1))

    expect(hidden.value).toBe(true)
  })

  it('shows near the top of the page', () => {
    const element = page()
    const { hidden } = mountWith(element)
    scrollTo(element, 300)

    scrollTo(element, HIDE_ON_SCROLL_TOP - 1)

    expect(hidden.value).toBe(false)
  })

  // The page has room made for the bar at its end, so the last card is never under it.
  it('shows at the end of the page', () => {
    const element = page()
    const { hidden } = mountWith(element)
    scrollTo(element, 300)

    scrollTo(element, 1400)

    expect(hidden.value).toBe(false)
  })

  it('never hides while it is not enabled, and shows when it is switched off', async () => {
    const element = page()
    const { hidden, enabled } = mountWith(element)
    scrollTo(element, 300)
    expect(hidden.value).toBe(true)

    enabled.value = false
    await nextTick()
    expect(hidden.value).toBe(false)

    scrollTo(element, 600)
    expect(hidden.value).toBe(false)
  })

  // The main column is not there on the sign-in page, and comes and goes with it.
  it('follows the page that scrolls as it comes and goes', async () => {
    const element = page()
    const { hidden, scroller } = mountWith(null)

    scroller.value = element
    await nextTick()
    scrollTo(element, 300)

    expect(hidden.value).toBe(true)
  })

  it('stops listening once unmounted', () => {
    const element = page()
    const remove = vi.spyOn(element, 'removeEventListener')
    const { wrapper } = mountWith(element)

    wrapper.unmount()

    expect(remove).toHaveBeenCalledWith('scroll', expect.any(Function))
  })
})
