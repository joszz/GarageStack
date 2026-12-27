import { beforeEach, describe, it, expect } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { CAR_DRAWINGS } from '@/assets/cars'
import type { Vehicle } from '@/services/vehicleApi'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { useVehicleStore } from '@/stores/vehicle'
import { buildCarMarkerIcon } from '@/utils/mapCarIcon'

const car: Vehicle = {
  id: 1,
  vin: 'FAKEVN00000000001',
  name: null,
  model: 'Test car',
  series: null,
  createdAt: '2026-01-01T00:00:00Z',
  vehicleType: 'bev',
  vehicleTypeOverride: null,
  hvBatteryCapacityKwh: null,
  supportsTargetSoc: false,
  hasPowerTailgate: false,
  seatHeatingMaxLevel: 3,
  hasSteeringWheelHeating: true,
  hasSunroof: false,
  canHeatBatteryNow: true,
}

beforeEach(() => {
  localStorage.clear()
  setActivePinia(createPinia())
})

describe('buildCarMarkerIcon', () => {
  // Regression guard: the rotation used to sit in a style attribute inside an HTML string,
  // which the Content-Security-Policy (style-src-attr 'none') blocks once Leaflet assigns it
  // with innerHTML, so the marker never turned. Building the element and setting the property
  // goes through the CSSOM instead.
  it('returns an element whose rotation is set as a style property', () => {
    const icon = buildCarMarkerIcon(150)
    const html = icon.options.html

    expect(html).toBeInstanceOf(HTMLElement)
    expect((html as HTMLElement).style.transform).toBe('rotate(150deg)')
    expect((html as HTMLElement).className).toContain('trip-marker--active')
  })

  it('falls back to north when the heading is not a number', () => {
    const icon = buildCarMarkerIcon(Number.NaN)

    expect((icon.options.html as HTMLElement).style.transform).toBe('rotate(0deg)')
  })

  it('draws the car chosen in the settings', () => {
    const viewBox = () =>
      (buildCarMarkerIcon(0).options.html as HTMLElement)
        .querySelector('svg.trip-marker-car-svg')
        ?.getAttribute('viewBox')

    expect(viewBox()).toBe(CAR_DRAWINGS.classic.viewBox)

    useUiSettingsStore().carModel = 'hs'
    expect(viewBox()).toBe(CAR_DRAWINGS.hs.viewBox)
  })

  it('draws a sunroof on a car that has one', () => {
    const shapes = () =>
      (buildCarMarkerIcon(0).options.html as HTMLElement).querySelectorAll('path')
    const plain = shapes().length

    useVehicleStore().vehicles = [{ ...car, hasSunroof: true }]

    expect(shapes().length).toBeGreaterThan(plain)
  })
})
