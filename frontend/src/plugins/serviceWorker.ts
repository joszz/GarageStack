/**
 * Keeps the page on the service worker's current version: a new worker replacing the one in
 * control reloads the page once. One that fails to install, which a download cut short by a lost
 * signal is enough for, is left to the browser: the worker in control stays, with all it saved for
 * use offline, and the browser tries the update again. `reload` is the page's own reload, which a
 * test hands in instead: jsdom will not let a test replace `location`.
 */
export function watchServiceWorkerUpdates(
  reload: () => void = () => window.location.reload(),
): void {
  if (!('serviceWorker' in navigator)) return

  let refreshing = false
  let controller = navigator.serviceWorker.controller
  navigator.serviceWorker.addEventListener('controllerchange', () => {
    const previous = controller
    controller = navigator.serviceWorker.controller
    // A first visit has no controller until the fresh worker claims the page, and that worker
    // serves the very build the page already runs. Reloading for it loaded every first visit
    // twice, which Lighthouse (it clears service workers before each run) scored as a redirect.
    if (!previous || refreshing) return
    refreshing = true
    reload()
  })
}
