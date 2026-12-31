import { beforeEach, describe, it, expect, vi } from 'vitest'
import { flushPromises, shallowMount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import TyreSetSetting from '../TyreSetSetting.vue'
import { useVehicleStore } from '@/stores/vehicle'
import type { VehicleTyreSet } from '@/services/tyreSetApi'

// By name: a generic component's prop types do not survive findComponent.
const settingsSelect = { name: 'SettingsSelect' }

const { vehicle, features, tyreSetApi, maintenanceApi } = vi.hoisted(() => ({
  vehicle: { activeVin: 'FAKEVN00000000001' },
  features: { weather: true as boolean | null, load: vi.fn<() => Promise<void>>() },
  tyreSetApi: {
    get: vi.fn<(vin: string) => Promise<VehicleTyreSet>>(),
    save: vi.fn<
      (vin: string, fitted: string | null, logItemId: number | null) => Promise<VehicleTyreSet>
    >(),
  },
  maintenanceApi: { list: vi.fn<(vin: string) => Promise<{ id: number; name: string }[]>>() },
}))

vi.mock('@/stores/vehicle', async () => {
  const { reactive } = await import('vue')
  const store = reactive(vehicle)
  return { useVehicleStore: () => store }
})
vi.mock('@/stores/features', () => ({ useFeaturesStore: () => features }))
vi.mock('@/composables/useConnection', () => ({ useConnection: () => ({ reachable: true }) }))
vi.mock('@/services/tyreSetApi', () => ({ tyreSetApi }))
vi.mock('@/services/maintenanceApi', () => ({ maintenanceApi }))

function mountSetting() {
  return shallowMount(TyreSetSetting, {
    global: {
      plugins: [
        createI18n({ legacy: false, locale: 'en', missingWarn: false, fallbackWarn: false }),
      ],
    },
  })
}

describe('TyreSetSetting', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    ;(useVehicleStore() as { activeVin: string | null }).activeVin = 'FAKEVN00000000001'
    features.weather = true
    features.load.mockResolvedValue()
    tyreSetApi.get.mockResolvedValue({ fitted: 'summer', fittedAt: null, logItemId: null })
    tyreSetApi.save.mockImplementation((_vin, fitted, logItemId) =>
      Promise.resolve({
        fitted: fitted as VehicleTyreSet['fitted'],
        fittedAt: null,
        logItemId,
      }),
    )
    maintenanceApi.list.mockResolvedValue([
      { id: 3, name: 'Oil change' },
      { id: 7, name: 'Tyre change' },
    ])
  })

  it('shows the tyres on the car and the maintenance items to log a swap under', async () => {
    const wrapper = mountSetting()
    await flushPromises()

    const [fitted, log] = wrapper.findAllComponents(settingsSelect)
    expect(fitted?.props('modelValue')).toBe('summer')
    expect(log?.props('modelValue')).toBe('none')
    expect(log?.props('options')).toEqual([
      { value: 'none', label: 'tyreSet.logNone' },
      { value: '3', label: 'Oil change' },
      { value: '7', label: 'Tyre change' },
    ])
  })

  it('saves the set chosen, keeping the item, and the item chosen, keeping the set', async () => {
    const wrapper = mountSetting()
    await flushPromises()

    wrapper.findAllComponents(settingsSelect)[1]?.vm.$emit('update:modelValue', '7')
    await flushPromises()
    wrapper.findAllComponents(settingsSelect)[0]?.vm.$emit('update:modelValue', 'unknown')
    await flushPromises()

    expect(tyreSetApi.save.mock.calls).toEqual([
      ['FAKEVN00000000001', 'summer', 7],
      ['FAKEVN00000000001', null, 7],
    ])
  })

  it('keeps what was saved for a car switched away from off the next one', async () => {
    const saves: ((set: VehicleTyreSet) => void)[] = []
    tyreSetApi.save.mockImplementation(() => new Promise((resolve) => saves.push(resolve)))
    const wrapper = mountSetting()
    await flushPromises()
    wrapper.findAllComponents(settingsSelect)[0]?.vm.$emit('update:modelValue', 'winter')

    ;(useVehicleStore() as { activeVin: string | null }).activeVin = 'FAKEVN00000000002'
    await flushPromises()
    saves[0]!({ fitted: 'winter', fittedAt: null, logItemId: null })
    await flushPromises()

    expect(wrapper.findAllComponents(settingsSelect)[0]?.props('modelValue')).toBe('summer')
  })

  it('has nothing to log for all-season tyres', async () => {
    tyreSetApi.get.mockResolvedValue({ fitted: 'all-season', fittedAt: null, logItemId: null })
    const wrapper = mountSetting()
    await flushPromises()

    expect(wrapper.findAllComponents(settingsSelect)).toHaveLength(1)
  })

  it('is not offered without the weather forecast', async () => {
    features.weather = false
    const wrapper = mountSetting()
    await flushPromises()

    expect(wrapper.findAllComponents(settingsSelect)).toHaveLength(0)
  })
})
