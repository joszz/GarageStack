// The release whose news this browser has seen, so the menu can point at it once after an update.

const SEEN_VERSION_KEY = 'garagestack-seen-version'

// Null for a preview build as well (0.45.2-preview.0.4): it has no notes of its own yet, and taking
// it for 0.45.2 would leave that release without its dot.
function numberOf(version: string): number[] | null {
  const match = /^v?(\d+)\.(\d+)\.(\d+)(?![\d-])/.exec(version)
  return match ? match.slice(1).map(Number) : null
}

/**
 * Whether `version` is a newer release than the one last seen here. A browser that is here for the
 * first time has missed nothing: it starts from this version.
 */
export function isUnseenVersion(version: string | null): boolean {
  const running = version === null ? null : numberOf(version)
  if (version === null || running === null) return false

  const seen = numberOf(localStorage.getItem(SEEN_VERSION_KEY) ?? '')
  if (seen === null) {
    markVersionSeen(version)
    return false
  }
  const changed = running.findIndex((part, index) => part !== seen[index])
  return changed !== -1 && running[changed]! > seen[changed]!
}

export function markVersionSeen(version: string | null): void {
  if (version !== null && numberOf(version)) localStorage.setItem(SEEN_VERSION_KEY, version)
}
