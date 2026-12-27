import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia, type Pinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import type { Vehicle } from '@/services/vehicleApi'
import type { Equipment } from '@/utils/equipment'
import { useVehicleStore } from '@/stores/vehicle'
import EquipmentSetting from '../EquipmentSetting.vue'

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

let pinia: Pinia

beforeEach(() => {
  pinia = createPinia()
  setActivePinia(pinia)
  useVehicleStore(pinia).vehicles = [{ ...car }]
})

function render(equipment: Equipment) {
  const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
  return mount(EquipmentSetting, {
    props: { equipment },
    global: { plugins: [pinia, i18n], stubs: { FontAwesomeIcon: true } },
  })
}

function checkbox(wrapper: ReturnType<typeof render>) {
  return wrapper.get<HTMLInputElement>('input[type=checkbox]')
}

describe('EquipmentSetting', () => {
  it('shows what the vehicle has saved, for each equipment', () => {
    useVehicleStore(pinia).vehicles = [
      { ...car, hasPowerTailgate: true, hasSteeringWheelHeating: false, hasSunroof: true },
    ]

    expect(checkbox(render('powerTailgate')).element.checked).toBe(true)
    expect(checkbox(render('steeringWheelHeating')).element.checked).toBe(false)
    expect(checkbox(render('sunroof')).element.checked).toBe(true)
  })

  it('names the equipment it is for', () => {
    expect(render('powerTailgate').text()).toContain('Power tailgate')
    expect(render('steeringWheelHeating').text()).toContain('Steering wheel heating')
    expect(render('sunroof').text()).toContain('Sunroof')
  })

  it('saves the switch on the active vehicle', async () => {
    const store = useVehicleStore(pinia)
    const save = vi.spyOn(store, 'setEquipment').mockResolvedValue()
    const wrapper = render('steeringWheelHeating')

    await checkbox(wrapper).setValue(false)
    await flushPromises()

    expect(save).toHaveBeenCalledWith('FAKEVN00000000001', 'steeringWheelHeating', false)
    expect(wrapper.find('[role=alert]').exists()).toBe(false)
  })

  it('says why saving failed, and switches back', async () => {
    const store = useVehicleStore(pinia)
    vi.spyOn(store, 'setEquipment').mockRejectedValue(new Error('Network error'))
    const wrapper = render('powerTailgate')

    await checkbox(wrapper).setValue(true)
    await flushPromises()

    expect(wrapper.get('[role=alert]').text()).not.toBe('')
    expect(checkbox(wrapper).element.checked).toBe(false)
  })
})
