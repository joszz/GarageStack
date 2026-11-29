import { describe, it, expect } from 'vitest'
import { ref } from 'vue'
import { useLoadingTracker } from '@/composables/useLoadingTracker'

/** An action that settles only when the test says so. */
function deferred() {
  let resolve!: () => void
  let reject!: (e: Error) => void
  const promise = new Promise<void>((res, rej) => {
    resolve = res
    reject = rej
  })
  return { promise, resolve, reject }
}

describe('useLoadingTracker', () => {
  it('stays loading until the last action settles', async () => {
    const { loading, withLoading } = useLoadingTracker()
    const first = deferred()
    const second = deferred()

    const running = [
      withLoading(ref(null), () => first.promise),
      withLoading(ref(null), () => second.promise),
    ]
    expect(loading.value).toBe(true)
    first.resolve()
    await running[0]
    expect(loading.value).toBe(true)
    second.resolve()
    await running[1]

    expect(loading.value).toBe(false)
  })

  it('keeps a failure in its own error ref, and clears it on the next try', async () => {
    const { withLoading } = useLoadingTracker()
    const error = ref<Error | null>(null)

    await withLoading(error, () => Promise.reject(new Error('offline')))
    expect(error.value?.message).toBe('offline')

    await withLoading(error, () => Promise.resolve())
    expect(error.value).toBeNull()
  })

  it('drops a failure that is no longer wanted when it comes', async () => {
    const { loading, withLoading } = useLoadingTracker()
    const error = ref<Error | null>(null)
    const slow = deferred()
    let wanted = true

    const pending = withLoading(
      error,
      () => slow.promise,
      () => wanted,
    )
    wanted = false
    slow.reject(new Error('timed out'))
    await pending

    expect(error.value).toBeNull()
    expect(loading.value).toBe(false)
  })
})
