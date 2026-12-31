<script setup lang="ts">
import '@/assets/liveTrip.css'
import '@/assets/tripLines.css'
import { computed, onUnmounted, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { useI18n } from 'vue-i18n'
import { LMap } from '@vue-leaflet/vue-leaflet'
import BrandLogo from '@/components/BrandLogo.vue'
import { useLeafletMap } from '@/composables/useLeafletMap'
import { useBasemap } from '@/composables/useBasemap'
import { useLiveTrip } from '@/composables/useLiveTrip'
import { useUnits } from '@/composables/useUnits'
import { formatTime } from '@/utils/format'
import { L, DEFAULT_MAP_CENTER, STILL_MARKER, type LeafletMap } from '@/utils/leaflet'
import { buildCarMarkerIcon, moveCarMarker } from '@/utils/mapCarIcon'

// A live trip link, opened by whoever it was sent to, without signing in: the car on a map while
// it drives, with the way it came since the link was made, and a line that says where the drive is.
// The token comes after the # of the address, which never reaches a server's log.

const { t } = useI18n()
const units = useUnits()
const routeInfo = useRoute()
const { trip, route, problem } = useLiveTrip(routeInfo.hash.replace(/^#/, ''))

const driving = computed(() => !problem.value && trip.value?.state === 'driving')
const position = computed(() => (driving.value ? (trip.value?.position ?? null) : null))

const status = computed(() => {
  if (problem.value === 'unknown') return t('liveTrip.unknown')
  if (problem.value === 'unreachable') return t('liveTrip.unreachable')
  if (!trip.value) return t('common.loading')
  if (trip.value.state === 'ended') return t('liveTrip.ended')
  if (trip.value.state === 'waiting') return t('liveTrip.waiting')
  const p = position.value
  if (!p) return t('liveTrip.setOff')
  const speed = p.speedKmh ? units.value.format('speed', p.speedKmh, { decimals: 0 }) : null
  const time = formatTime(p.recordedAt)
  return speed ? t('liveTrip.drivingAt', { speed, time }) : t('liveTrip.drivingSeen', { time })
})

const until = computed(() =>
  trip.value && trip.value.state !== 'ended' && !problem.value
    ? t('liveTrip.until', { time: formatTime(trip.value.expiresAt) })
    : null,
)

const wrapper = ref<HTMLElement | null>(null)
const { mapInstance, bindMapReady } = useLeafletMap(wrapper)
useBasemap(mapInstance)
let routeLine: L.Polyline | null = null
let carMarker: L.Marker | null = null

// The car where it is now, turned its way, and the way it came behind it. The view follows the car.
function draw() {
  const map = mapInstance.value
  const p = position.value
  if (!map || !p) return
  const here: [number, number] = [p.latitude, p.longitude]
  if (route.value.length >= 2) {
    if (routeLine) routeLine.setLatLngs(route.value)
    else
      routeLine = L.polyline(route.value, {
        className: 'route-line',
        weight: 4,
        opacity: 0.8,
      }).addTo(map)
  }
  if (carMarker) moveCarMarker(carMarker, here, p.heading)
  else
    carMarker = L.marker(here, { ...STILL_MARKER, icon: buildCarMarkerIcon(p.heading ?? 0) }).addTo(
      map,
    )
  map.setView(here, map.getZoom(), { animate: false })
}

function onMapReady(map: LeafletMap) {
  bindMapReady(map, draw)
}

function clear() {
  routeLine?.remove()
  routeLine = null
  carMarker?.remove()
  carMarker = null
}

// The map goes with the position: once the drive ends, its layers go with it.
watch([position, route], () => (position.value ? draw() : clear()))

onUnmounted(clear)
</script>

<template>
  <main class="live-trip">
    <header class="live-trip__header">
      <BrandLogo tile class="live-trip__brand">
        <span class="live-trip__title" role="heading" aria-level="1">{{
          t('liveTrip.title')
        }}</span>
      </BrandLogo>
      <div class="live-trip__status">
        <p role="status" aria-live="polite">
          <font-awesome-icon
            v-if="driving"
            icon="tower-broadcast"
            class="live-trip__live"
            aria-hidden="true"
          />
          {{ status }}
        </p>
        <p v-if="until" class="text-sm text-muted">{{ until }}</p>
      </div>
    </header>

    <div v-if="position" ref="wrapper" class="live-trip__map">
      <LMap
        :zoom="15"
        :center="DEFAULT_MAP_CENTER"
        :options="{ zoomControl: true }"
        class="live-trip__canvas"
        @ready="onMapReady"
      />
    </div>
    <p v-else class="live-trip__empty text-muted">
      <font-awesome-icon :icon="trip?.state === 'ended' ? 'flag-checkered' : 'car'" />
    </p>
  </main>
</template>
