import { onScopeDispose, readonly, ref } from 'vue'

/**
 * The current time, moved on every `intervalMs`, for what ages while the page stays open with no
 * new data to recompute it.
 */
export function useNow(intervalMs = 60_000) {
  const now = ref(Date.now())
  const timer = setInterval(() => {
    now.value = Date.now()
  }, intervalMs)
  onScopeDispose(() => clearInterval(timer))
  return readonly(now)
}
