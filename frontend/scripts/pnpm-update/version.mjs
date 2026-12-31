/** How long a release has to be out before we take it, the same as the cooldown in dependabot.yml. */
export const COOLDOWN_DAYS = 3

const parts = (version) => version.split('.').map(Number)

function compare(a, b) {
  const [left, right] = [parts(a), parts(b)]
  const index = left.findIndex((part, i) => part !== right[i])
  return index === -1 ? 0 : left[index] - right[index]
}

/**
 * The newest pnpm release to move to, or null when `current` is the one to stay on. Only releases
 * of the same major that are stable, not deprecated and past the cooldown count.
 *
 * @param {{ versions: Record<string, { deprecated?: string }>, time: Record<string, string> }} registry
 *   what the npm registry answers for the package
 * @param {string} current the pinned version
 * @param {Date} now
 */
export function newestRelease(registry, current, now) {
  const latestDate = now.getTime() - COOLDOWN_DAYS * 24 * 60 * 60 * 1000
  const candidates = Object.entries(registry.versions)
    .filter(([version, { deprecated }]) => /^\d+\.\d+\.\d+$/.test(version) && !deprecated)
    .map(([version]) => version)
    .filter((version) => parts(version)[0] === parts(current)[0])
    .filter((version) => compare(version, current) > 0)
    .filter((version) => Date.parse(registry.time[version]) <= latestDate)
  return candidates.sort(compare).at(-1) ?? null
}

/** Replaces the one place `pattern` matches, and fails when there is not exactly one. */
export function replaceOnce(text, pattern, replacement) {
  const count = [...text.matchAll(new RegExp(pattern, 'g'))].length
  if (count !== 1) throw new Error(`Expected ${pattern} once, found it ${count} times`)
  return text.replace(pattern, replacement)
}
