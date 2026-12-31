import { defineStore } from 'pinia'
import { ref } from 'vue'

/** Lets the button in the menu ask the sky behind the page for fireworks. */
export const useFireworksStore = defineStore('fireworks', () => {
  /** How often someone asked. */
  const requests = ref(0)

  function launch() {
    requests.value++
  }

  return { requests, launch }
})
