import { onUnmounted, ref, watch } from 'vue'
import type { Ref } from 'vue'
import { scrollParent } from '@/utils/viewport'

// A screen of the list ahead of its end, so more is there before the end shows.
const MARGIN = '0px 0px 100% 0px'

/**
 * Calls `onReached` whenever the sentinel, an empty element after a list, comes within a screen of
 * view, so the list can grow before its end shows. The sentinel is the element bound to
 * `sentinelRef`, unless one is given, for a list rendered by a child component that exposes its
 * own. It is watched for as long as it is on the page, however often it comes and goes.
 */
export function useScrollSentinel(
  onReached: () => void,
  sentinel?: Readonly<Ref<HTMLElement | null>>,
) {
  const sentinelRef = ref<HTMLElement | null>(null)
  const watched = sentinel ?? sentinelRef
  let observer: IntersectionObserver | null = null

  function disconnect() {
    observer?.disconnect()
    observer = null
  }

  watch(
    watched,
    (element) => {
      disconnect()
      if (!element) return
      // The margin only reaches past an element that scrolls when that element is the root.
      observer = new IntersectionObserver(
        (seen) => {
          if (seen[seen.length - 1]?.isIntersecting) onReached()
        },
        { root: scrollParent(element), rootMargin: MARGIN },
      )
      observer.observe(element)
    },
    { flush: 'post' },
  )

  /**
   * Asks again whether the sentinel is in view: the observer only reports a change, and a list
   * that grew without pushing the sentinel out of view has not changed anything.
   */
  function recheck() {
    if (!observer || !watched.value) return
    observer.unobserve(watched.value)
    observer.observe(watched.value)
  }

  onUnmounted(disconnect)

  return { sentinelRef, recheck }
}
