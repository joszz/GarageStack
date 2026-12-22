import { onUnmounted, readonly, ref, watch, type Ref } from 'vue'

/** How far the page has to move one way before the bar follows, so a finger's jitter does not. */
export const HIDE_ON_SCROLL_STEP = 8

/** Near the top of the page the bar always shows: there is nothing yet to make room for. */
export const HIDE_ON_SCROLL_TOP = 48

/**
 * Whether a bar along the screen's bottom edge should step out of the way of the page: true while
 * `scroller` is scrolled down, false again as soon as it is scrolled up, is near its top or has
 * reached its end, where the page has room made for the bar. Always false while `enabled` is.
 */
export function useHideOnScroll(
  scroller: Readonly<Ref<HTMLElement | null>>,
  enabled: () => boolean,
): Readonly<Ref<boolean>> {
  const hidden = ref(false)
  // Where the page was when the bar last moved, or last stayed for the step being too small.
  let last = 0

  function onScroll() {
    const element = scroller.value
    if (!element) return
    // An iPhone bounces past either end: the bounce is no scroll of the user's.
    const top = Math.max(0, element.scrollTop)
    const atEnd = top + element.clientHeight >= element.scrollHeight - 1
    if (!enabled() || top < HIDE_ON_SCROLL_TOP || atEnd) {
      hidden.value = false
      last = top
      return
    }
    const step = top - last
    if (Math.abs(step) < HIDE_ON_SCROLL_STEP) return
    hidden.value = step > 0
    last = top
  }

  watch(
    scroller,
    (element, previous) => {
      previous?.removeEventListener('scroll', onScroll)
      element?.addEventListener('scroll', onScroll, { passive: true })
      last = element?.scrollTop ?? 0
    },
    { immediate: true },
  )
  watch(enabled, (on) => {
    if (!on) hidden.value = false
  })
  onUnmounted(() => scroller.value?.removeEventListener('scroll', onScroll))

  return readonly(hidden)
}
