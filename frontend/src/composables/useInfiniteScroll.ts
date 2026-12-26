import { ref, computed, watch } from 'vue'
import type { Ref } from 'vue'
import { useScrollSentinel } from './useScrollSentinel'

/**
 * Shows `items` a page at a time, one more each time the sentinel after them comes near (see
 * useScrollSentinel, also for `sentinel`), and as many as it takes to fill a tall screen.
 */
export function useInfiniteScroll<T>(
  items: Readonly<Ref<readonly T[]>>,
  pageSize: number,
  sentinel?: Readonly<Ref<HTMLElement | null>>,
) {
  const displayCount = ref(pageSize)

  const displayItems = computed(() => items.value.slice(0, displayCount.value))

  const { sentinelRef, recheck } = useScrollSentinel(() => {
    if (displayCount.value < items.value.length) displayCount.value += pageSize
  }, sentinel)

  // A page that did not fill the screen, or other items, can leave the sentinel in view: still
  // there means another page.
  watch([items, displayCount], recheck, { flush: 'post' })

  /** Back to the first page, for a list that now shows something else. */
  function reset() {
    displayCount.value = pageSize
  }

  /** Shows whole pages up to at least the first `count` items, for one further down the list. */
  function showAtLeast(count: number) {
    if (count > displayCount.value) displayCount.value = Math.ceil(count / pageSize) * pageSize
  }

  return { displayItems, sentinelRef, reset, showAtLeast }
}
