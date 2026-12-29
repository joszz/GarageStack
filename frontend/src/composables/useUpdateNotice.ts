import { readonly, ref } from 'vue'
import { updatesApi } from '@/services/updatesApi'

// One answer for the whole app: the menu shows it, the What's new dialog and the demo renew it.
const version = ref<string | null>(null)

/**
 * The version of a newer release, or null. Asked when the menu mounts: the API asks GitHub once a
 * day, so asking more often would only repeat its answer. What the dialog learns in between goes in
 * through {@link apply}, so the two never disagree. Failing to ask changes nothing: an update notice
 * is never worth an error.
 */
export function useUpdateNotice() {
  async function refresh() {
    try {
      const info = await updatesApi.get()
      apply(info.updateAvailable ? info.latestVersion : null)
    } catch {
      // Offline, or an older API without the endpoint.
    }
  }

  function apply(newerVersion: string | null) {
    version.value = newerVersion
  }

  return { version: readonly(version), refresh, apply }
}
