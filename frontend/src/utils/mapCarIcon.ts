import { L } from '@/utils/leaflet'
import { CAR_DRAWINGS, carMarkup } from '@/assets/cars'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { useVehicleStore } from '@/stores/vehicle'
import type { LatLng } from '@/utils/geo'

const CAR_ICON_SIZE: [number, number] = [24, 46]
const CAR_ICON_ANCHOR: [number, number] = [12, 23]

// Live car icon marking the vehicle's current position while a trip is in progress - used by
// both MapView (replacing the end-of-trip flag) and the dashboard's location preview. Rotated
// to the vehicle's current heading (0deg = north, matching the drawings' forward-facing-up
// artwork). It is the car chosen in the settings, with a sunroof if the car has one; a change to
// either while the marker is on the map shows with the car's next report, which sets the icon anew. See .trip-marker--active / .trip-marker-car-svg
// in main.css for styling - kept there (not view-scoped CSS) so it renders correctly even when
// MapView's own chunk hasn't loaded yet.
//
// The icon is built as a DOM element rather than an HTML string because the rotation has to be
// applied through the style property: the Content-Security-Policy sets style-src-attr 'none',
// which blocks any style attribute that comes from parsed markup, and Leaflet assigns string
// html with innerHTML. Setting the property directly goes through the CSSOM, which is allowed.
export function buildCarMarkerIcon(headingDeg: number) {
  const heading = Number.isFinite(headingDeg) ? headingDeg : 0
  const drawing = CAR_DRAWINGS[useUiSettingsStore().carModel]
  const markup = carMarkup(drawing, useVehicleStore().activeVehicle?.hasSunroof ?? false)

  const marker = document.createElement('div')
  marker.className = 'trip-marker trip-marker--active'
  marker.style.transform = `rotate(${heading}deg)`
  marker.innerHTML = `<svg viewBox="${drawing.viewBox}" class="trip-marker-car-svg">${markup}</svg>`

  return L.divIcon({
    className: '',
    html: marker,
    iconSize: CAR_ICON_SIZE,
    iconAnchor: CAR_ICON_ANCHOR,
  })
}

/** Moves a live car marker to where the car now is, turned to its heading. */
export function moveCarMarker(marker: L.Marker, position: LatLng, heading: number | null): void {
  marker.setLatLng(position)
  marker.setIcon(buildCarMarkerIcon(heading ?? 0))
}
