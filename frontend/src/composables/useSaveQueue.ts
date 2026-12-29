import { computed, nextTick, ref } from 'vue'

// One queue for the whole page rather than one a component: a note left by closing its dialog is
// still on its way when the dialog is opened again.
let queue: Promise<unknown> = Promise.resolve()

/**
 * Saves My world's changes one after another, each once the page shows the one before. The server
 * takes a town's or a stamp's fields together, so a change has to be built from what the last one
 * left: `change` runs when its turn comes and reads the props then. Goes on after the component is
 * gone, so nothing typed is lost by closing a dialog.
 *
 * @param reload Reads the page again; done once the answer is in.
 */
export function useSaveQueue(reload: () => Promise<unknown>) {
  const waiting = ref(0)
  const failure = ref<unknown>(null)

  /** Resolves to whether it was saved; a failure is kept to be shown. */
  function save(change: () => Promise<unknown>): Promise<boolean> {
    waiting.value += 1
    const turn = queue.then(async () => {
      try {
        failure.value = null
        await change()
        await reload()
        // The components get the new reading with the next render.
        await nextTick()
        return true
      } catch (e) {
        failure.value = e
        return false
      } finally {
        waiting.value -= 1
      }
    })
    queue = turn
    return turn
  }

  return { save, failure, saving: computed(() => waiting.value > 0) }
}
