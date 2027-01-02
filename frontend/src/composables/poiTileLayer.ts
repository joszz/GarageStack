/**
 * The engine behind the map's point-of-interest layers. Charging stations, fuel stations and
 * service areas all work the same way: fetch by viewport tile, remember which tiles have been
 * covered, cache the items, and redraw a clustered marker layer from that cache. Only where the
 * items come from and how they are drawn differs, which is what the options below describe.
 */
import { watch, type Ref } from 'vue'
import { MarkerClusterGroup as ClusterGroup } from 'leaflet.markercluster'
import { L, type LeafletMap } from '@/utils/leaflet'
import { newestRequest } from '@/utils/newestRequest'

type MarkerClusterGroup = L.FeatureGroup & {
  addLayers: (layers: L.Layer[]) => MarkerClusterGroup
}

const MARKER_SIZE: L.PointExpression = [28, 28]
const MARKER_ANCHOR: L.PointExpression = [14, 14]

// No stylesheet: the plugin animates clusters itself, and these layers draw their own cluster
// icons, so MarkerCluster.Default.css would have nothing to style.
function createMarkerCluster(
  clusterClassName: string,
  clusterLabel: (count: number) => string,
): MarkerClusterGroup {
  // leaflet.markercluster ships types for Leaflet 2, which do not line up with @types/leaflet 1.9;
  // at run time it extends the Leaflet 1.9 FeatureGroup this app uses.
  return new ClusterGroup({
    maxClusterRadius: 60,
    animate: true,
    // A viewport can hold thousands of stations; clustering them in slices keeps the page
    // responsive while a large layer is drawn.
    chunkedLoading: true,
    iconCreateFunction: (cluster) => {
      const count = cluster.getChildCount()
      return L.divIcon({
        className: '',
        // The number alone says nothing to a screen reader, to which this is a button.
        html: `<div class="${clusterClassName}"><span aria-hidden="true">${count}</span><span class="visually-hidden">${escapeHtml(clusterLabel(count))}</span></div>`,
        iconSize: [36, 36],
        iconAnchor: [18, 18],
      })
    },
  }) as unknown as MarkerClusterGroup
}

/**
 * @param title The place's name, as its popup heads it: the name a screen reader gives the marker,
 *   which is a button that opens the popup, and the tooltip a mouse shows over it.
 * @param popupHtml Built when the popup first opens rather than for every marker up front: most
 *   of a layer's markers are never clicked.
 */
export function createMarker(
  latitude: number,
  longitude: number,
  markerClassName: string,
  glyph: string,
  title: string,
  popupHtml: () => string,
): L.Marker {
  const icon = L.divIcon({
    className: '',
    html: `<div class="${markerClassName}">${glyph}</div>`,
    iconSize: MARKER_SIZE,
    iconAnchor: MARKER_ANCHOR,
  })
  return L.marker([latitude, longitude], { icon, title }).bindPopup(() => popupHtml())
}

function createDebouncer() {
  let timer: ReturnType<typeof setTimeout> | null = null
  return {
    trigger(fn: () => void, delayMs: number) {
      if (timer !== null) clearTimeout(timer)
      timer = setTimeout(() => {
        timer = null
        fn()
      }, delayMs)
    },
    cancel() {
      if (timer !== null) clearTimeout(timer)
      timer = null
    },
  }
}

// OSM/Open Charge Map data is crowd-editable - never trust it to be free of markup, so every
// externally-sourced string interpolated into a Leaflet popup (which uses innerHTML) must be escaped.
export function escapeHtml(value: string): string {
  return value
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;')
}

// Tiles are half-degree cells; the server caches per cell, so the client tracks which cells it
// has already pulled instead of refetching on every pan.
function tileKey(lat: number, lng: number): string {
  return `${Math.floor(lat * 2)},${Math.floor(lng * 2)}`
}

function computeVisibleTileKeys(map: LeafletMap): string[] {
  const bounds = map.getBounds()
  const minCellLat = Math.floor(bounds.getSouth() * 2)
  const maxCellLat = Math.floor(bounds.getNorth() * 2)
  const minCellLng = Math.floor(bounds.getWest() * 2)
  const maxCellLng = Math.floor(bounds.getEast() * 2)
  const keys: string[] = []
  for (let lat = minCellLat; lat <= maxCellLat; lat++) {
    for (let lng = minCellLng; lng <= maxCellLng; lng++) {
      keys.push(`${lat},${lng}`)
    }
  }
  return keys
}

/** What a finished fetch tells the layer about whether the viewport is fully covered yet. */
interface FetchOutcome {
  /** The server says it has more to give within this radius. */
  hasMore: boolean
  /** This response contained at least one item the layer had not seen. */
  newItems: boolean
  /** Items held by the layer after this response. */
  cached: number
}

export interface TileLayerOptions<T> {
  map: Ref<LeafletMap | null>
  /** Layer is switched on: off means "no markers", not "keep what is drawn". */
  enabled: Ref<boolean>
  /** Preconditions other than the toggle, e.g. a vehicle type the server needs. */
  ready?: () => boolean
  clusterClassName: string
  /** What a screen reader calls a cluster of so many. */
  clusterLabel: (count: number) => string
  idOf: (item: T) => string
  fetchItems: (
    center: { lat: number; lng: number },
    radiusKm: number,
  ) => Promise<{ items: T[]; hasMore: boolean }>
  toMarker: (item: T) => L.Marker
  /** Client-side filter, applied on redraw so filter changes never cost an API call. */
  include?: (item: T) => boolean
  /** Whether tiles are still missing from the viewport after this response. */
  moreToFetch: (outcome: FetchOutcome) => boolean
  chainDelayMs: (outcome: FetchOutcome) => number
  onLoadingChange: (delta: number) => void
}

/**
 * One on-demand, clustered marker layer: fetches by viewport tile, caches what it has seen,
 * and redraws from that cache. Charging stations, fuel stations and service areas differ only
 * in where their items come from and how they are drawn, which is what the options describe.
 */
export function createTileLayer<T>(options: TileLayerOptions<T>) {
  const { map, enabled, clusterClassName, clusterLabel, idOf, fetchItems, toMarker, include } =
    options
  const items = new Map<string, T>()
  // One marker per item, made the first time it is drawn and reused by every redraw after it: a
  // filter change or a newly fetched tile then only changes which markers the cluster holds.
  const markers = new Map<string, L.Marker>()
  const loadedTiles = new Set<string>()
  const debouncer = createDebouncer()
  let cluster: MarkerClusterGroup | null = null
  let clusterMap: LeafletMap | null = null
  const fetches = newestRequest()

  function removeCluster() {
    cluster?.remove()
    cluster = null
    clusterMap = null
  }

  function clear() {
    removeCluster()
    loadedTiles.clear()
    items.clear()
    markers.clear()
  }

  function markerFor(id: string, item: T): L.Marker {
    let marker = markers.get(id)
    if (!marker) {
      marker = toMarker(item)
      markers.set(id, marker)
    }
    return marker
  }

  function redraw() {
    const instance = map.value
    if (!instance) return
    if (!enabled.value || items.size === 0) {
      removeCluster()
      return
    }

    const visible: L.Marker[] = []
    for (const [id, item] of items) {
      if (include && !include(item)) continue
      visible.push(markerFor(id, item))
    }

    // Always one bulk add: the cluster group reclusters once for the whole set, where adding
    // markers one at a time reclusters and redraws after every single one.
    if (cluster && clusterMap === instance) {
      cluster.clearLayers()
      cluster.addLayers(visible)
      return
    }

    // A new group is filled before it goes on the map, so the markers are clustered without the
    // page being touched until the result is shown.
    removeCluster()
    cluster = createMarkerCluster(clusterClassName, clusterLabel)
    cluster.addLayers(visible)
    cluster.addTo(instance)
    clusterMap = instance
  }

  function boundsRadiusKm(instance: LeafletMap): number {
    const bounds = instance.getBounds()
    const distanceM = bounds.getCenter().distanceTo(bounds.getNorthEast())
    return Math.min(Math.ceil(distanceM / 1000), 200)
  }

  async function load(overrideRadiusKm?: number): Promise<void> {
    const instance = map.value
    if (!instance || !enabled.value) {
      clear()
      return
    }
    // Not a failure, just too early: whatever the layer is waiting for reloads it when it lands.
    if (options.ready && !options.ready()) return

    const center = instance.getBounds().getCenter()
    // A radius override is an explicit "fetch this area now", so it skips the tile bookkeeping.
    const visibleKeys = overrideRadiusKm ? null : computeVisibleTileKeys(instance)
    if (visibleKeys && visibleKeys.every((key) => loadedTiles.has(key))) return

    const isNewest = fetches.start()
    const radiusKm = overrideRadiusKm ?? boundsRadiusKm(instance)
    options.onLoadingChange(1)
    try {
      const response = await fetchItems({ lat: center.lat, lng: center.lng }, radiusKm)
      // A newer request or a toggle-off happened while this was in flight.
      if (!isNewest() || !enabled.value) return

      let newItems = false
      for (const item of response.items) {
        const id = idOf(item)
        if (items.has(id)) continue
        items.set(id, item)
        newItems = true
      }

      loadedTiles.add(tileKey(center.lat, center.lng))
      if (newItems) redraw()
      if (!visibleKeys) return

      const outcome: FetchOutcome = { hasMore: response.hasMore, newItems, cached: items.size }
      if (!options.moreToFetch(outcome)) {
        // Nothing left for this viewport: mark it done so panning back costs no requests.
        for (const key of visibleKeys) loadedTiles.add(key)
      } else if (enabled.value && visibleKeys.some((key) => !loadedTiles.has(key))) {
        debouncer.trigger(() => load(), options.chainDelayMs(outcome))
      }
    } catch {
      // Every POI source is best-effort: rate limits, outages and offline are all non-fatal.
    } finally {
      options.onLoadingChange(-1)
    }
  }

  /** Debounced load, for bursts of map movement. A layer that is off ignores it. */
  function scheduleLoad(delayMs: number) {
    if (!enabled.value) return
    debouncer.trigger(() => load(), delayMs)
  }

  function dispose() {
    debouncer.cancel()
    clear()
  }

  // One watch per layer covers every reason it turns on or off: the settings toggle, and the
  // vehicle type making it irrelevant (no charging stations for an HEV, no fuel for a BEV).
  watch(enabled, (on) => {
    if (on) load()
    else clear()
  })

  return { items, load, redraw, clear, scheduleLoad, dispose }
}
