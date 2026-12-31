<script setup lang="ts">
import '@/assets/mapAim.css'
import { onBeforeUnmount, ref, useId, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import type { LeafletMap } from '@/utils/leaflet'

/**
 * The keyboard's way to point at a place on a map, for a map where a tap puts something down. The
 * arrow keys move the map and + and - zoom it, as on every map; this draws a cross over its middle
 * meanwhile, and Enter or Space is a tap there. Goes beside the map, in the box the map fills.
 */
const props = defineProps<{ map: LeafletMap | null }>()
const emit = defineEmits<{ place: [latitude: number, longitude: number] }>()

const { t } = useI18n()
const hintId = useId()

// Only while the map has the keyboard's focus: after a click on the map Enter would otherwise put
// something at a middle nobody was shown.
const aiming = ref(false)
// Announced, as nothing else says so to who cannot see the map. Cleared by the next key.
const placed = ref(false)

let container: HTMLElement | null = null

function onFocus() {
  aiming.value = container?.matches(':focus-visible') ?? false
}

function stop() {
  aiming.value = false
  placed.value = false
}

function onKeydown(event: KeyboardEvent) {
  // Not a key for something on the map: a marker, a zoom button.
  if (event.target !== container || event.key === 'Tab') return
  placed.value = false
  if (event.key !== 'Enter' && event.key !== ' ') {
    aiming.value = true
    return
  }
  event.preventDefault()
  if (!aiming.value) {
    aiming.value = true
    return
  }
  const centre = props.map?.getCenter()
  if (!centre || event.repeat) return
  emit('place', centre.lat, centre.lng)
  placed.value = true
}

function unbind() {
  container?.removeEventListener('focus', onFocus)
  container?.removeEventListener('blur', stop)
  container?.removeEventListener('pointerdown', stop)
  container?.removeEventListener('keydown', onKeydown)
  container = null
  stop()
}

watch(
  () => props.map,
  (map) => {
    unbind()
    if (!map) return
    container = map.getContainer()
    container.setAttribute('aria-describedby', hintId)
    container.addEventListener('focus', onFocus)
    container.addEventListener('blur', stop)
    container.addEventListener('pointerdown', stop)
    container.addEventListener('keydown', onKeydown)
  },
  { immediate: true },
)
onBeforeUnmount(unbind)
</script>

<template>
  <div v-show="aiming" class="map-aim">
    <span class="map-aim__cross" aria-hidden="true" />
    <p :id="hintId" class="map-aim__hint text-xs">{{ t('common.mapAim.hint') }}</p>
  </div>
  <span class="visually-hidden" role="status">{{ placed ? t('common.mapAim.placed') : '' }}</span>
</template>
