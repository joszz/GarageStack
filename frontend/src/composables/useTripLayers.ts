import { computed, nextTick, onUnmounted, watch, type Ref } from 'vue'
import { storeToRefs } from 'pinia'
import type { TripMatch } from '@/composables/useTripMatch'
import type { TelemetrySnapshot, Trip } from '@/services/vehicleApi'
import { useMapSettingsStore } from '@/stores/settingsMap'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { heatLayer as createHeatLayer } from '@/utils/heatLayer'
import { fitToPoints, L, STILL_MARKER, type LeafletMap } from '@/utils/leaflet'
import { buildCarMarkerIcon, moveCarMarker } from '@/utils/mapCarIcon'
import { speedLimitSegments } from '@/utils/speedLimits'
import { speedSegments, speedToColor, tripLineClass } from '@/utils/speedColors'
import { latLngsOf } from '@/utils/geo'
import { addedStretches, phoneStretches } from '@/utils/tripSources'
import { readToken } from '@/utils/theme'
import { tripEndIcon, tripStartIcon } from '@/utils/tripMarkers'

type HeatPoints = Parameters<typeof createHeatLayer>[0]

export interface TripLayersOptions {
  map: Ref<LeafletMap | null>
  trips: Ref<Trip[]>
  /** The trip drawn on its own, as an index into `trips`; null draws them all. */
  selectedIndex: Ref<number | null>
  /** The trip being driven right now, whose end is the car rather than a flag. */
  activeIndex: Ref<number | null>
  status: Ref<TelemetrySnapshot | null>
  /** Where the car is while driving: the live position, else the active trip's last fix. */
  activeCarLatLng: Ref<[number, number] | null>
  /** The selected trip's snapped line, once the matcher has it. */
  selectedMatch: Ref<TripMatch | null>
  /** Whether the selected trip is drawn in speed limit colours. */
  limitColoursShown: Ref<boolean>
  heatPoints: Ref<HeatPoints>
  /** A trip's line was clicked. */
  onSelect: (index: number) => void
  /**
   * The trip the view was opened to show, as an index into `trips`, once they have arrived;
   * asked once, and null when there is none or it is not among them.
   */
  takePendingSelection: () => number | null
}

/**
 * Draws trips on the map with Leaflet: every trip as a line with the heatmap under them, or one
 * selected trip on its own, coloured by speed or by speed limit when asked, with its start and
 * finish. Frames the map on what it shows and keeps the live car marker moving. Leaflet is
 * imperative, so this redraws on every change that affects the picture.
 */
export function useTripLayers(o: TripLayersOptions) {
  const settings = useUiSettingsStore()
  const { heatmapEnabled, routeOutlineEnabled, speedOverlayEnabled, speedLimitOverlayEnabled } =
    storeToRefs(useMapSettingsStore())

  let heatLayer: L.Layer | null = null
  let routeLines: L.Polyline[] = []
  let startMarker: L.Marker | null = null
  let endMarker: L.Marker | null = null
  let mapUpdateRaf: number | null = null
  let hasCenteredOnStatus = false
  // Where the redraw after a deselection centres instead of framing every trip, when the car
  // was asked for.
  let carToShow: [number, number] | null = null

  const allPoints = computed<[number, number][]>(() =>
    o.trips.value.flatMap((trip) => latLngsOf(trip.points)),
  )

  function clearRouteLines() {
    routeLines.forEach((l) => l.remove())
    routeLines = []
    if (startMarker) {
      startMarker.remove()
      startMarker = null
    }
    if (endMarker) {
      endMarker.remove()
      endMarker = null
    }
  }

  function buildHeatLayer() {
    const map = o.map.value
    if (!map || o.heatPoints.value.length === 0 || !heatmapEnabled.value) return
    const layer = createHeatLayer(o.heatPoints.value, {
      radius: 18,
      blur: 22,
      maxZoom: 17,
      gradient: {
        0.4: readToken('--series-1', '#3b82f6'),
        0.65: readToken('--series-3', '#f59e0b'),
        1.0: readToken('--series-4', '#ef4444'),
      },
    })
    if (heatLayer) heatLayer.remove()
    heatLayer = layer.addTo(map)
  }

  function removeHeatLayer() {
    if (heatLayer) {
      heatLayer.remove()
      heatLayer = null
    }
  }

  function buildRouteLines() {
    const map = o.map.value
    if (!map) return
    clearRouteLines()
    o.trips.value.forEach((trip, i) => {
      const pts = latLngsOf(trip.points)
      if (pts.length < 2) return
      if (routeOutlineEnabled.value) {
        const border = L.polyline(pts, {
          className: 'route-outline',
          weight: 7,
          opacity: 0.4,
        })
        border.on('click', () => o.onSelect(i))
        border.addTo(map)
        routeLines.push(border)
      }
      const line = L.polyline(pts, { className: tripLineClass(i), weight: 3, opacity: 0.75 })
      line.on('click', () => o.onSelect(i))
      line.addTo(map)
      routeLines.push(line)
      drawAddedStretches(trip, null, 3)
    })
  }

  // The stretches nobody saw the car drive (to a parking spot, or placed by hand) are dashed: a
  // line in the map's own colour over them cuts the trip's colour into dashes.
  function drawAddedStretches(trip: Trip, match: TripMatch | null, weight: number) {
    const map = o.map.value
    if (!map) return
    for (const run of phoneStretches(trip.points, match)) {
      const phone = L.polyline(run, {
        className: 'trip-phone-line',
        weight,
        dashArray: '2 8',
        interactive: false,
      })
      phone.addTo(map)
      routeLines.push(phone)
    }
    for (const run of addedStretches(trip.points, match)) {
      const dashes = L.polyline(run, {
        className: 'trip-added-line',
        weight,
        dashArray: '6 8',
        interactive: false,
      })
      dashes.addTo(map)
      routeLines.push(dashes)
    }
  }

  function buildSelectedLine() {
    const map = o.map.value
    const idx = o.selectedIndex.value
    if (!map || idx === null) return
    clearRouteLines()
    const trip = o.trips.value[idx]
    if (!trip) return
    const pts = trip.points
    if (pts.length < 2) return

    // The snapped line when there is one, the raw fixes until then: the map never waits on the
    // matcher, it redraws once the answer lands.
    const match = o.selectedMatch.value
    const coords = match?.coordinates ?? latLngsOf(pts)

    if (routeOutlineEnabled.value) {
      const border = L.polyline(coords, {
        className: 'route-outline',
        weight: 9,
        opacity: 0.4,
      })
      border.addTo(map)
      routeLines.push(border)
    }

    if (o.limitColoursShown.value && match) {
      // Colour follows the road rather than the fixes here: one layer per stretch that shares a
      // verdict, so a trip is a handful of lines instead of one per vertex.
      for (const { coordinates, state } of speedLimitSegments(match)) {
        const segment = L.polyline(coordinates, {
          className: `trip-limit-line trip-limit-line--${state}`,
          weight: 5,
          opacity: 1,
          lineCap: 'square',
        })
        segment.addTo(map)
        routeLines.push(segment)
      }
    } else if (speedOverlayEnabled.value) {
      for (const { coordinates, speed } of speedSegments(trip, match)) {
        const color = speedToColor(speed)
        const segment = L.polyline(coordinates, {
          // A stretch without a speed keeps the trip's own colour.
          ...(color ? { color } : { className: tripLineClass(idx) }),
          weight: 5,
          opacity: 1,
          lineCap: 'square',
        })
        segment.addTo(map)
        routeLines.push(segment)
      }
    } else {
      const line = L.polyline(coords, { className: tripLineClass(idx), weight: 5, opacity: 1 })
      line.addTo(map)
      routeLines.push(line)
    }

    drawAddedStretches(trip, match, 5)
    buildTripMarkers(trip, idx)
  }

  function buildTripMarkers(trip: Trip, realIdx: number) {
    const map = o.map.value
    if (!map || trip.points.length === 0) return

    const start = trip.points[0]
    if (!start) return

    // The ends only mark where the trip went; a tap on them reaches the trip's line under them.
    startMarker = L.marker([start.latitude, start.longitude], {
      ...STILL_MARKER,
      icon: tripStartIcon(),
    }).addTo(map)

    if (realIdx === o.activeIndex.value && o.activeCarLatLng.value) {
      endMarker = L.marker(o.activeCarLatLng.value, {
        ...STILL_MARKER,
        icon: buildCarMarkerIcon(o.status.value?.heading ?? 0),
      }).addTo(map)
      return
    }

    const end = trip.points[trip.points.length - 1]
    if (!end) return

    endMarker = L.marker([end.latitude, end.longitude], {
      ...STILL_MARKER,
      icon: tripEndIcon(),
    }).addTo(map)
  }

  function fitPoints(pts: [number, number][]) {
    if (o.map.value) fitToPoints(o.map.value, pts, 32)
  }

  function fitAll() {
    const s = o.status.value
    if (allPoints.value.length > 0) {
      fitPoints(allPoints.value)
    } else if (s?.latitude != null && s?.longitude != null) {
      o.map.value?.setView([s.latitude, s.longitude], 14, { animate: false })
    }
  }

  function fitTrip(trip: Trip) {
    fitPoints(latLngsOf(trip.points))
  }

  /**
   * Draws the trips as they now are: the trip the view was opened for, once it is among them, or
   * else whichever is selected, on its own; or every trip with the heatmap. The trips and the
   * map's first layout can arrive in either order, so neither may draw over a selection the
   * other has already made. `frame` moves the map onto what is drawn; a selected trip stays
   * where the person left it unless it is the first picture.
   */
  function drawTrips(frame: boolean) {
    const pending = o.takePendingSelection()
    // Selecting draws and frames the trip on its own (the selectedIndex watch below).
    if (pending !== null && pending !== o.selectedIndex.value) {
      o.onSelect(pending)
      return
    }
    const idx = o.selectedIndex.value
    if (idx !== null) {
      removeHeatLayer()
      buildSelectedLine()
      const trip = o.trips.value[idx]
      if (frame && trip) fitTrip(trip)
      return
    }
    buildHeatLayer()
    buildRouteLines()
    if (frame) fitAll()
  }

  /**
   * The first picture once the map exists: every trip, framed, or the car when there are none
   * yet. Later arrivals of trips redraw on their own.
   */
  function drawInitial() {
    const map = o.map.value
    const s = o.status.value
    if (!map) return
    if (allPoints.value.length > 0) {
      drawTrips(true)
    } else if (s?.latitude != null && s?.longitude != null) {
      hasCenteredOnStatus = true
      map.setView([s.latitude, s.longitude], 14, { animate: false })
    }
  }

  /**
   * Centres on the car at street level, dropping any selected trip. The redraw that dropping the
   * selection sets off would otherwise frame every trip, a frame after the car was shown.
   */
  function showCar(latLng: [number, number]) {
    if (o.selectedIndex.value === null) {
      o.map.value?.setView(latLng, 14, { animate: false })
      return
    }
    carToShow = latLng
    o.selectedIndex.value = null
  }

  // Leaflet operations are deferred to the next animation frame so the Vue DOM
  // update (active state CSS transition, popover enter) renders cleanly before
  // the canvas GPU layer is torn down and rebuilt.
  function scheduleMapUpdate(update: () => void) {
    if (mapUpdateRaf !== null) cancelAnimationFrame(mapUpdateRaf)
    mapUpdateRaf = requestAnimationFrame(() => {
      mapUpdateRaf = null
      update()
    })
  }

  // Center on car position only once on initial load. Subsequent status updates (SignalR
  // reconnects every ~60s) must not move the map away from where the user is looking.
  watch(o.status, (s) => {
    if (!o.map.value || s?.latitude == null || s?.longitude == null) return
    if (!hasCenteredOnStatus && allPoints.value.length === 0) {
      hasCenteredOnStatus = true
      o.map.value.setView([s.latitude, s.longitude], 14, { animate: false })
    }
  })

  // Keep the active trip's car marker following the live position/heading while it's the
  // selected trip, without a full rebuild (would reset the speed-overlay/route-outline state).
  watch(o.status, (s) => {
    if (!endMarker || o.selectedIndex.value === null) return
    if (o.selectedIndex.value !== o.activeIndex.value) return
    if (s?.latitude == null || s?.longitude == null) return
    moveCarMarker(endMarker, [s.latitude, s.longitude], s.heading)
  })

  // When trips load after the map is ready, rebuild layers and fit. A period or route without any
  // clears the map, which stays where it is.
  watch(allPoints, async (pts) => {
    if (!o.map.value) return
    if (pts.length === 0) {
      clearRouteLines()
      removeHeatLayer()
      return
    }
    await nextTick()
    drawTrips(o.selectedIndex.value === null)
  })

  // Trip selection drives map display and popover position.
  watch(o.selectedIndex, (idx) => {
    scheduleMapUpdate(() => {
      if (idx === null) {
        if (heatmapEnabled.value) buildHeatLayer()
        buildRouteLines()
        if (carToShow) o.map.value?.setView(carToShow, 14, { animate: false })
        else fitAll()
        carToShow = null
      } else {
        removeHeatLayer()
        buildSelectedLine()
        const trip = o.trips.value[idx]
        if (trip) fitTrip(trip)
      }
    })
  })

  // Heatmap toggle while no trip is selected
  watch(heatmapEnabled, (enabled) => {
    if (o.selectedIndex.value !== null) return
    if (enabled) buildHeatLayer()
    else removeHeatLayer()
  })

  // The lines follow a theme through the stylesheet; the heatmap is a canvas, drawn anew.
  watch([() => settings.effectiveTheme, () => settings.colorTheme], () => {
    if (heatLayer) buildHeatLayer()
  })

  // Speed overlay toggle while a trip is selected. Only one of the two overlays can colour the same
  // line, so switching one on switches the other off rather than letting one quietly win.
  watch(speedOverlayEnabled, (on) => {
    if (on) speedLimitOverlayEnabled.value = false
    if (o.selectedIndex.value === null) return
    scheduleMapUpdate(buildSelectedLine)
  })

  watch(speedLimitOverlayEnabled, (on) => {
    if (on) speedOverlayEnabled.value = false
    if (o.selectedIndex.value === null) return
    scheduleMapUpdate(buildSelectedLine)
  })

  // Route outline toggle: rebuild whichever layer is currently active
  watch(routeOutlineEnabled, () => {
    scheduleMapUpdate(() => {
      if (o.selectedIndex.value === null) buildRouteLines()
      else buildSelectedLine()
    })
  })

  // The snapped line lands a moment after the trip was drawn from its raw fixes, and disappears
  // again when snapping is switched off: either way the selected trip is redrawn in place.
  watch(o.selectedMatch, () => {
    if (o.selectedIndex.value === null) return
    scheduleMapUpdate(buildSelectedLine)
  })

  onUnmounted(() => {
    if (mapUpdateRaf !== null) cancelAnimationFrame(mapUpdateRaf)
    removeHeatLayer()
  })

  return { drawInitial, showCar }
}
