import { beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en'
import { useMapSettingsStore } from '@/stores/settingsMap'
import { useUiSettingsStore } from '@/stores/settingsUi'
import MapFilterPanel from '../MapFilterPanel.vue'

// The slider and the dropdowns are libraries of their own; what goes in and comes out is ours.
vi.mock('@vueform/slider', () => ({
  default: defineComponent({
    name: 'PowerSlider',
    props: {
      modelValue: { type: Array, required: true },
      format: { type: Function, default: null },
    },
    emits: ['update:modelValue'],
    setup: () => () => h('i'),
  }),
}))
vi.mock('@vueform/multiselect', () => ({
  default: defineComponent({
    name: 'TagSelect',
    props: {
      modelValue: { type: Array, required: true },
      options: { type: Array, required: true },
      loading: Boolean,
    },
    emits: ['update:modelValue'],
    setup: () => () => h('i'),
  }),
}))

const ToolbarPanel = defineComponent({
  name: 'ToolbarPanel',
  props: { count: { type: Number, required: true } },
  setup:
    (_, { slots }) =>
    () =>
      h('div', slots.default?.()),
})

function panel(car: { fuel?: boolean; charge?: boolean }) {
  const wrapper = mount(MapFilterPanel, {
    props: {
      carTakesFuel: car.fuel ?? false,
      carTakesCharge: car.charge ?? false,
      fuelBrands: ['Brand A', 'Brand B'],
      brandsLoading: false,
      routes: [{ id: 4, name: 'Home to the office' }],
    },
    global: {
      plugins: [createI18n({ legacy: false, locale: 'en', messages: { en } })],
      stubs: {
        FontAwesomeIcon: true,
        ToolbarPanel,
        PeriodFilter: true,
        FavouriteRouteFilter: true,
      },
    },
  })
  const slider = () => wrapper.getComponent({ name: 'PowerSlider' })
  return {
    wrapper,
    slider,
    count: () => wrapper.getComponent(ToolbarPanel).props('count'),
    range: () => wrapper.get('.charging-power-filter__range').text(),
    selects: () => wrapper.findAllComponents({ name: 'TagSelect' }),
  }
}

describe('MapFilterPanel', () => {
  beforeEach(() => {
    localStorage.clear()
    setActivePinia(createPinia())
  })

  it('offers only the filters the car has a use for', () => {
    const electric = panel({ charge: true })
    expect(electric.selects()).toHaveLength(0)
    expect(electric.wrapper.find('.charging-power-filter').exists()).toBe(true)

    const hybrid = panel({ fuel: true })
    expect(hybrid.selects()).toHaveLength(2)
    expect(hybrid.selects()[1]!.props('options')).toEqual(['Brand A', 'Brand B'])
    expect(hybrid.wrapper.find('.charging-power-filter').exists()).toBe(false)
  })

  it('keeps no upper limit for a slider at its end, and says the range in words', async () => {
    const settings = useMapSettingsStore()
    const { slider, range } = panel({ charge: true })
    expect(slider().props('modelValue')).toEqual([0, 350])
    expect(range()).toBe('Any')

    slider().vm.$emit('update:modelValue', [50, 150])
    await Promise.resolve()
    expect([settings.chargingMinPowerKw, settings.chargingMaxPowerKw]).toEqual([50, 150])
    expect(range()).toBe('50 kW - 150 kW')

    slider().vm.$emit('update:modelValue', [50, 350])
    await Promise.resolve()
    expect(settings.chargingMaxPowerKw).toBe(0)
    expect(range()).toBe('50 kW - 350+ kW')
  })

  it("names the slider's ends in its tooltips", () => {
    const format = panel({ charge: true }).slider().props('format') as (value: number) => string
    expect([0, 50, 350].map((value) => format(value))).toEqual(['Any', '50', '350+'])
  })

  it('counts a filter once it narrows something, and only for a car that has it', async () => {
    const settings = useMapSettingsStore()
    const ui = useUiSettingsStore()
    const electric = panel({ charge: true })
    const hybrid = panel({ fuel: true })
    expect([electric.count(), hybrid.count()]).toEqual([0, 0])

    settings.chargingMinPowerKw = 50
    settings.chargingMaxPowerKw = 150
    settings.fuelTypeFilter = ['diesel']
    settings.fuelBrandFilter = ['Brand A']
    await Promise.resolve()
    expect([electric.count(), hybrid.count()]).toEqual([1, 2])

    ui.mapRouteId = 4
    ui.mapPeriod = { preset: 'last7', from: null, to: null }
    await Promise.resolve()
    expect([electric.count(), hybrid.count()]).toEqual([3, 4])

    // A route that is gone narrows nothing.
    ui.mapRouteId = 99
    await Promise.resolve()
    expect(electric.count()).toBe(2)
  })
})
