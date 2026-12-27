import { flushPromises } from '@vue/test-utils'

/**
 * Stands in for the browser's IntersectionObserver, which jsdom does not have: test-setup.ts
 * installs it, and it reports the end of a list in view only when a test says so.
 */
export class FakeIntersectionObserver {
  static readonly active = new Set<FakeIntersectionObserver>()

  readonly targets = new Set<Element>()

  constructor(
    private readonly callback: IntersectionObserverCallback,
    readonly options: IntersectionObserverInit = {},
  ) {
    FakeIntersectionObserver.active.add(this)
  }

  observe(target: Element) {
    this.targets.add(target)
  }

  unobserve(target: Element) {
    this.targets.delete(target)
  }

  disconnect() {
    this.targets.clear()
    FakeIntersectionObserver.active.delete(this)
  }

  reportInView() {
    const entries = [...this.targets].map(
      (target) => ({ target, isIntersecting: true }) as unknown as IntersectionObserverEntry,
    )
    if (entries.length > 0) this.callback(entries, this as unknown as IntersectionObserver)
  }
}

/** Every list on the page scrolled to its end, once. */
export async function scrollToTheEnd() {
  for (const observer of FakeIntersectionObserver.active) observer.reportInView()
  await flushPromises()
}
