import { afterEach, describe, expect, it, vi } from 'vitest'
import { enableAutoUnmount, mount } from '@vue/test-utils'
import { defineComponent, h, nextTick, ref, shallowRef } from 'vue'
import { useInfiniteScroll } from '../useInfiniteScroll'
import { FakeIntersectionObserver, scrollToTheEnd } from '@/__tests__/fakeIntersectionObserver'

enableAutoUnmount(afterEach)

const numbers = (count: number) => Array.from({ length: count }, (_, i) => i)

async function mountList(count: number) {
  const items = shallowRef(numbers(count))
  const listed = ref(true)
  let list!: ReturnType<typeof useInfiniteScroll<number>>
  mount(
    defineComponent(() => {
      list = useInfiniteScroll(items, 10)
      return () =>
        h(
          'div',
          { style: 'overflow-y: auto' },
          listed.value ? [h('i', { ref: list.sentinelRef })] : [],
        )
    }),
    { attachTo: document.body },
  )
  await nextTick()
  return { items, listed, list, shown: () => list.displayItems.value.length }
}

describe('useInfiniteScroll', () => {
  it('adds a page each time the end comes near, up to the last item', async () => {
    const { shown } = await mountList(25)

    expect(shown()).toBe(10)
    await scrollToTheEnd()
    expect(shown()).toBe(20)
    await scrollToTheEnd()
    await scrollToTheEnd()
    expect(shown()).toBe(25)
  })

  it('watches the end a screen ahead, inside the element that scrolls', async () => {
    await mountList(25)

    const [observer] = FakeIntersectionObserver.active
    expect(observer!.options.root).toBeInstanceOf(HTMLElement)
    expect(observer!.options.rootMargin).toBe('0px 0px 100% 0px')
  })

  it('asks again after a page or other items, which a tall screen may not have filled', async () => {
    const { items } = await mountList(25)
    const observe = vi.spyOn([...FakeIntersectionObserver.active][0]!, 'observe')

    await scrollToTheEnd()
    expect(observe).toHaveBeenCalledTimes(1)
    items.value = numbers(40)
    await nextTick()
    expect(observe).toHaveBeenCalledTimes(2)
  })

  it('keeps its place when items change, and starts over only when told to', async () => {
    const { items, list, shown } = await mountList(35)
    await scrollToTheEnd()

    items.value = numbers(34)
    await nextTick()
    expect(shown()).toBe(20)
    list.reset()
    expect(shown()).toBe(10)
  })

  it('shows whole pages up to an item further down', async () => {
    const { list, shown } = await mountList(35)

    list.showAtLeast(12)
    expect(shown()).toBe(20)
    list.showAtLeast(3)
    expect(shown()).toBe(20)
  })

  it('watches the end again after the list went away and came back', async () => {
    const { listed, shown } = await mountList(25)

    listed.value = false
    await nextTick()
    expect(FakeIntersectionObserver.active.size).toBe(0)
    listed.value = true
    await nextTick()
    await scrollToTheEnd()
    expect(shown()).toBe(20)
  })
})
