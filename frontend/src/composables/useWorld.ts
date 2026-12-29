import { computed, onUnmounted, ref, shallowRef, watch } from 'vue'
import { useVehicleStore } from '@/stores/vehicle'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { worldApi, type WorldAlbum, type WorldView } from '@/services/worldApi'
import { GEOCODE_MAX_ATTEMPTS, GEOCODE_RETRY_DELAY_MS } from '@/services/mapApi'

/** How often the stamps found so far are shown while the towns are still being looked up. */
const SHOW_FOUND_EVERY_MS = 8_000

/**
 * My world of the active car: loads it, asks again while the server is still reading a long
 * history, and has the towns looked up that are not known yet, showing them as they come in. Starts
 * over when the car changes; an answer for a car left meanwhile is dropped.
 */
export function useWorld() {
  const vehicleStore = useVehicleStore()
  const settings = useUiSettingsStore()

  const world = shallowRef<WorldView | null>(null)
  const album = shallowRef<WorldAlbum | null>(null)
  const loading = ref(false)
  const error = ref<unknown>(null)
  /** True while towns are being looked up, which takes a second or more each. */
  const lookingUp = ref(false)
  const vin = computed(() => vehicleStore.activeVin)

  // Counts the loads, so one overtaken by another car leaves the page to the newer one.
  let run = 0

  // Counts the answers asked for, so one that arrives after a newer one is dropped: a change just
  // saved must not be undone on screen by a reading from before it.
  let asked = 0

  /** Reads the page again, and answers how many trips the server has yet to read; 0 once another load took over. */
  async function refresh(forVin: string, isCurrent: () => boolean): Promise<number> {
    const turn = ++asked
    const [nextWorld, nextAlbum] = await Promise.all([worldApi.get(forVin), worldApi.album(forVin)])
    if (!isCurrent()) return 0
    if (turn === asked) {
      world.value = nextWorld
      album.value = nextAlbum
    }
    return nextWorld.tripsPending
  }

  async function lookUpTowns(forVin: string, isCurrent: () => boolean) {
    lookingUp.value = true
    let unseen = false
    let shownAt = Date.now()
    try {
      let misses = 0
      while (isCurrent() && misses < GEOCODE_MAX_ATTEMPTS) {
        const round = await worldApi.lookUp(forVin)
        if (!isCurrent()) return
        if (round.found > 0) {
          misses = 0
          unseen = true
          // Not after every round: each reads the whole world again, and there may be a hundred.
          if (Date.now() - shownAt >= SHOW_FOUND_EVERY_MS) {
            await refresh(forVin, isCurrent)
            unseen = false
            shownAt = Date.now()
          }
        }
        if (!round.available || !round.pending) break
        if (round.found === 0) {
          misses += 1
          await new Promise((resolve) => setTimeout(resolve, GEOCODE_RETRY_DELAY_MS))
        }
      }
    } catch {
      // The page has what is known so far; the next visit asks for the rest.
    }
    if (unseen && isCurrent()) await refresh(forVin, isCurrent).catch(() => undefined)
    if (isCurrent()) lookingUp.value = false
  }

  async function load() {
    const current = ++run
    const isCurrent = () => current === run
    world.value = null
    album.value = null
    error.value = null
    lookingUp.value = false
    loading.value = true
    try {
      // Opened by its address, no other page has asked for the cars yet: once they are in, the
      // watch below loads the active one.
      if (!vin.value) {
        await vehicleStore.fetchVehicles()
        if (isCurrent() && !vin.value) error.value = vehicleStore.vehiclesError
        return
      }
      const forVin = vin.value
      // Each answer reads another part of a long history, so this ends; the count only guards
      // against a server that reads nothing.
      let pending = await refresh(forVin, isCurrent)
      while (pending > 0) {
        const left = await refresh(forVin, isCurrent)
        if (left >= pending) break
        pending = left
      }
      if (isCurrent() && settings.placeNamesEnabled) void lookUpTowns(forVin, isCurrent)
    } catch (e) {
      if (isCurrent()) error.value = e
    } finally {
      if (isCurrent()) loading.value = false
    }
  }

  /** Reads both again after a change, without blanking the page. */
  async function reload() {
    if (!vin.value) return
    const current = run
    await refresh(vin.value, () => current === run)
  }

  watch(vin, load, { immediate: true })
  onUnmounted(() => {
    run += 1
  })

  return { vin, world, album, loading, error, lookingUp, load, reload }
}
