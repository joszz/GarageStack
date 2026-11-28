import { onScopeDispose, readonly, ref, watch } from 'vue'

/** How long Font Awesome's `spin` takes for one turn (its `--fa-animation-duration` default). */
export const SPIN_TURN_MS = 2000

/**
 * Whether an icon that shows work going on should turn. It starts with the work, or with
 * {@link start} when the press comes first, and stops at the end of a whole turn once the work is
 * done: a quick answer still gets one full turn, and the icon never snaps back from halfway.
 */
export function useSpin(active: () => boolean, turnMs = SPIN_TURN_MS) {
  const spinning = ref(false)
  let startedAt = 0
  let timer: ReturnType<typeof setTimeout> | null = null

  function clearTimer() {
    if (timer !== null) {
      clearTimeout(timer)
      timer = null
    }
  }

  // At the next whole turn the icon stops, unless the work is still running then: it stops at the
  // whole turn after the work ends instead, which the watcher below asks for.
  function stopAtWholeTurn() {
    clearTimer()
    const elapsed = Date.now() - startedAt
    timer = setTimeout(
      () => {
        timer = null
        if (!active()) spinning.value = false
      },
      turnMs - (elapsed % turnMs),
    )
  }

  function start() {
    if (!spinning.value) {
      spinning.value = true
      startedAt = Date.now()
    }
    stopAtWholeTurn()
  }

  watch(active, (now) => {
    if (now) start()
    else if (spinning.value) stopAtWholeTurn()
  })
  if (active()) start()

  onScopeDispose(clearTimer)

  return { spinning: readonly(spinning), start }
}
