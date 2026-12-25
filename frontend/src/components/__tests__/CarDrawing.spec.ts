import { beforeEach, describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { CAR_DRAWINGS } from '@/assets/cars'
import type { Vehicle } from '@/services/vehicleApi'
import { useVehicleStore } from '@/stores/vehicle'
import CarDrawing from '../CarDrawing.vue'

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

const paths = (markup: string) => markup.split('<path').length - 1
const { markup, sunroof } = CAR_DRAWINGS.hs

beforeEach(() => {
  localStorage.clear()
  setActivePinia(createPinia())
})

describe('CarDrawing', () => {
  it('draws the model, with a plain roof while no car is known', () => {
    const wrapper = mount(CarDrawing, { props: { model: 'hs' } })

    expect(wrapper.get('svg').attributes('viewBox')).toBe(CAR_DRAWINGS.hs.viewBox)
    expect(wrapper.findAll('path')).toHaveLength(paths(markup))
  })

  it('has a sunroof when the car on screen has one, and loses it when it does not', async () => {
    const store = useVehicleStore()
    store.vehicles = [{ ...car, hasSunroof: true }]
    const wrapper = mount(CarDrawing, { props: { model: 'hs' } })

    expect(wrapper.findAll('path')).toHaveLength(paths(markup + sunroof))

    store.vehicles = [car]
    await wrapper.vm.$nextTick()

    expect(wrapper.findAll('path')).toHaveLength(paths(markup))
  })

  it('draws what stands open, named, and shuts it again', async () => {
    const wrapper = mount(CarDrawing, {
      props: { model: 'hs', open: { doorFl: 'Driver', boot: 'Boot' } },
    })

    expect(wrapper.findAll('.car-opening title').map((title) => title.text())).toStrictEqual([
      'Driver',
      'Boot',
    ])
    expect(wrapper.get('.car-opening--doorFl').findAll('path').length).toBeGreaterThan(0)

    await wrapper.setProps({ open: {} })

    expect(wrapper.find('.car-opening').exists()).toBe(false)
  })
})
