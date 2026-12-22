import { computed, ref } from 'vue'
import type { Ref } from 'vue'
import { asError } from '@/utils/errors'

/**
 * Counts in-flight async actions so `loading` stays true until the last one settles, and runs
 * each action with its own error ref. Concurrent calls (e.g. Promise.all on mount) therefore
 * cannot have one action's success silently overwrite another action's error. The stores of one
 * car's data use it through useCarRequests.
 */
export function useLoadingTracker() {
  const loadingCount = ref(0)
  const loading = computed(() => loadingCount.value > 0)

  /**
   * Runs `fn`, keeping its failure in `errorRef`. `isWanted` says whether the answer still
   * matters when it comes: a failure for a car switched away from, or for a request a newer one
   * replaced, is dropped as its answer would be, so it never shows on the page that followed.
   */
  async function withLoading(
    errorRef: Ref<Error | null>,
    fn: () => Promise<void>,
    isWanted: () => boolean = () => true,
  ) {
    loadingCount.value++
    errorRef.value = null
    try {
      await fn()
    } catch (e) {
      if (isWanted()) errorRef.value = asError(e)
    } finally {
      loadingCount.value--
    }
  }

  return { loadingCount, loading, withLoading }
}
