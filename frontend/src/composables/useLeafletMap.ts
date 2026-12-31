import { nextTick, onUnmounted, shallowRef, type Ref } from 'vue'
import { i18n } from '@/i18n'
import type { LeafletMap } from '@/utils/leaflet'

// A map the keyboard moves is a stop for Tab, so it says what it is, and that the arrow keys are its
// own rather than the screen reader's.
function nameMap(map: LeafletMap) {
  if (map.options?.keyboard === false) return
  const container = map.getContainer?.()
  container?.setAttribute('role', 'application')
  container?.setAttribute('aria-label', i18n.global.t('common.map'))
}

/**
 * Shared @ready wiring for Leaflet map views: stores the map instance, keeps it in sync with
 * its wrapper's size via ResizeObserver (when a wrapper ref is given), and defers afterReady
 * until the browser has actually laid out the container. Without the requestAnimationFrame,
 * clientHeight is still 0 on mobile right after nextTick because the flex/grid layout pass
 * hasn't run yet.
 */
export function useLeafletMap(wrapperRef?: Ref<HTMLElement | null>) {
  const mapInstance = shallowRef<LeafletMap | null>(null)
  let resizeObserver: ResizeObserver | null = null
  let generation = 0

  function unbindMap() {
    generation += 1
    resizeObserver?.disconnect()
    resizeObserver = null
    mapInstance.value = null
  }

  function bindMapReady(map: LeafletMap, afterReady?: (map: LeafletMap) => void) {
    unbindMap()
    mapInstance.value = map
    nameMap(map)
    const current = generation

    if (wrapperRef?.value) {
      resizeObserver = new ResizeObserver(() => {
        if (current === generation) map.invalidateSize()
      })
      resizeObserver.observe(wrapperRef.value)
    }

    nextTick(() => {
      requestAnimationFrame(() => {
        if (current !== generation) return
        map.invalidateSize()
        afterReady?.(map)
      })
    })
  }

  onUnmounted(unbindMap)

  return { mapInstance, bindMapReady, unbindMap }
}
