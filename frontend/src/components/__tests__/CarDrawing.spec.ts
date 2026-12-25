import { beforeEach, describe, expect, it, vi } from 'vitest'
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { CAR_DRAWINGS } from '@/assets/cars'
import type { Vehicle } from '@/services/vehicleApi'
import { CAR_MODEL_IDS } from '@/stores/settingsShared'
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

  it.each(CAR_MODEL_IDS)('lights up the open windows of %s, under its doors', (model) => {
    const open = { windowFl: "Driver's window", windowFr: "Passenger's window" }
    const wrapper = mount(CarDrawing, { props: { model, open } })
    const windows = wrapper.get('.car-windows')

    expect(windows.findAll('title').map((title) => title.text())).toStrictEqual(Object.values(open))
    expect(windows.findAll('.car-window')).toHaveLength(2)
    expect(windows.element.nextElementSibling).toBe(wrapper.get('.car-panels').element)
  })

  it.each(CAR_MODEL_IDS)(
    'shows an open window of %s in its door while that is open',
    async (model) => {
      const wrapper = mount(CarDrawing, {
        props: {
          model,
          open: { windowFl: "Driver's window", doorFl: 'Driver', doorFr: 'Passenger' },
        },
      })

      expect(wrapper.find('.car-opening--windowFl').exists()).toBe(false)
      expect(
        wrapper.findAll('.car-opening--window-open').map((door) => door.get('title').text()),
      ).toStrictEqual(['Driver'])
      expect(wrapper.findAll('.car-opening--window-open .car-door-glass')).toHaveLength(1)

      await wrapper.setProps({ open: { windowFl: "Driver's window" } })

      expect(wrapper.find('.car-opening--windowFl').exists()).toBe(true)
      expect(wrapper.find('.car-opening--window-open').exists()).toBe(false)
    },
  )

  it('has windows opened one after the other glow in step', async () => {
    class Glow {
      startTime: number | null = null
    }
    const swing = { startTime: 5 }
    const glows: Glow[] = []
    vi.stubGlobal('CSSAnimation', Glow)
    Element.prototype.getAnimations = () => {
      const glow = new Glow()
      glows.push(glow)
      return [glow, swing] as unknown as Animation[]
    }
    try {
      const wrapper = mount(CarDrawing, { props: { model: 'hs', open: { windowFl: 'One' } } })
      await wrapper.setProps({ open: { windowFl: 'One', windowFr: 'Two' } })
    } finally {
      Reflect.deleteProperty(Element.prototype, 'getAnimations')
      vi.unstubAllGlobals()
    }

    expect(glows.map((glow) => glow.startTime)).toStrictEqual([0, 0])
    expect(swing.startTime).toBe(5)
  })
})
