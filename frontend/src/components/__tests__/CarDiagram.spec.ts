import { beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import { CAR_DRAWINGS } from '@/assets/cars'
import type { ChargingNow } from '@/composables/useChargingNow'
import { useDashboardSettingsStore } from '@/stores/settingsDashboard'
import { useUiSettingsStore } from '@/stores/settingsUi'
import CarDiagram from '../CarDiagram.vue'

// The dialogs chart with Chart.js; stand-ins that say whether they are open, and what they show,
// and remember whether they were open the moment they mounted.
const openAtMount = vi.hoisted(() => [] as boolean[])
const modalStub = (name: string) =>
  defineComponent({
    name,
    props: { open: Boolean, level: { type: String, default: null } },
    setup: (props) => {
      openAtMount.push(props.open)
      return () =>
        h('div', { class: name, 'data-open': String(props.open), 'data-level': props.level })
    },
  })

vi.mock('@/components/TyreHistoryModal.vue', () => ({ default: modalStub('tyre-history') }))
vi.mock('@/components/TemperatureHistoryModal.vue', () => ({
  default: modalStub('temperature-history'),
}))
vi.mock('@/components/LevelHistoryModal.vue', () => ({ default: modalStub('level-history') }))

vi.mock('@/composables/useTyrePressureThresholds', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/composables/useTyrePressureThresholds')>()
  const { ref } = await import('vue')
  return {
    ...actual,
    useTyrePressureThresholds: () => ref(actual.DEFAULT_TYRE_PRESSURE_THRESHOLDS),
  }
})

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

function mountDiagram(props: Record<string, unknown> = {}) {
  return mount(CarDiagram, {
    props: {
      frontLeft: 2.4,
      frontRight: 2.4,
      rearLeft: 2.4,
      rearRight: 2.4,
      fuelLevelPercent: 60,
      ...props,
    },
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
  })
}

beforeEach(() => {
  setActivePinia(createPinia())
  openAtMount.length = 0
})

describe('CarDiagram', () => {
  it('draws the chosen car, with the tyre dots at its axles and the labels where they were', async () => {
    const wrapper = mountDiagram()
    const at = (selector: string, attribute: string) =>
      wrapper.findAll(selector).map((el) => Number(el.attributes(attribute)))
    const car = () => wrapper.get('.tyre-diagram__car svg').attributes('viewBox')

    expect(car()).toBe(CAR_DRAWINGS.classic.viewBox)
    expect(at('.tyre-indicator-dot', 'cy')).toStrictEqual([145, 145, 327, 327])

    useUiSettingsStore().carModel = 'hs'
    await flushPromises()

    const { front, rear } = CAR_DRAWINGS.hs.axles
    expect(car()).toBe(CAR_DRAWINGS.hs.viewBox)
    expect(at('.tyre-indicator-dot', 'cy')).toStrictEqual([front, front, rear, rear])
    expect(at('.tyre-indicator-line', 'y1')).toStrictEqual([front, front, rear, rear])
    expect(at('.tyre-indicator-line', 'y2')).toStrictEqual([131, 131, 341, 341])
  })

  it('draws the car with what is open standing open, and no badge over it', () => {
    const wrapper = mountDiagram({
      driverDoorOpen: true,
      passengerDoorOpen: false,
      rearRightDoorOpen: null,
      trunkOpen: true,
      bonnetOpen: true,
      sunroofOpen: true,
    })

    expect(
      wrapper.findAll('.car-opening').map((part) => part.attributes('class')?.split('--')[1]),
    ).toStrictEqual(expect.arrayContaining(['doorFl', 'boot', 'bonnet', 'sunroof']))
    expect(wrapper.findAll('.car-opening')).toHaveLength(4)
    expect(wrapper.get('.car-opening--doorFl title').text()).toBe(en.vehicle.doors_detail.driver)
    expect(wrapper.find('.car-badge').exists()).toBe(false)
  })

  it('gives an open part the drawing does not have a badge instead', () => {
    useUiSettingsStore().carModel = 'cyberster'
    const wrapper = mountDiagram({ driverDoorOpen: true, rearLeftDoorOpen: true })

    expect(wrapper.findAll('.car-opening')).toHaveLength(1)
    expect(wrapper.findAll('.car-badge')).toHaveLength(1)
    expect(wrapper.get('.car-badge--doorRl').attributes('title')).toBe(
      en.vehicle.doors_detail.rearLeft,
    )
  })

  it('lights up each open window, and gives one the drawing does not have a badge', async () => {
    const wrapper = mountDiagram({
      driverWindowOpen: true,
      passengerWindowOpen: false,
      rearLeftWindowOpen: null,
      rearRightWindowOpen: true,
    })
    const names = () => wrapper.findAll('.car-windows title').map((title) => title.text())
    const { driver, rearRight } = en.vehicle.windows_detail

    expect(names()).toStrictEqual([driver, rearRight])
    expect(wrapper.find('.car-badge').exists()).toBe(false)

    useUiSettingsStore().carModel = 'cyberster'
    await flushPromises()

    expect(names()).toStrictEqual([driver])
    expect(wrapper.get('.car-badge--windowRr').attributes('title')).toBe(rearRight)
  })

  it('leaves the history dialogs out until one is asked for', () => {
    const wrapper = mountDiagram()

    expect(wrapper.find('.tyre-history').exists()).toBe(false)
    expect(wrapper.find('.level-history').exists()).toBe(false)
  })

  it("opens the tyre history from a tyre's pressure, mounted closed first", async () => {
    const wrapper = mountDiagram()

    await wrapper.find('.tyre-label').trigger('click')
    await flushPromises()

    // Mounted closed, then opened: its fade-in and its fetch both start from the change.
    expect(openAtMount).toEqual([false])
    expect(wrapper.find('.tyre-history').attributes('data-open')).toBe('true')
  })

  it('opens the temperature history from a temperature, and closes it again', async () => {
    const wrapper = mountDiagram({ interiorTemperature: 21, exteriorTemperature: 14 })

    await wrapper.find('.diagram-temperature--exterior').trigger('click')
    await flushPromises()

    expect(openAtMount).toEqual([false])
    expect(wrapper.find('.temperature-history').attributes('data-open')).toBe('true')

    wrapper.findComponent({ name: 'temperature-history' }).vm.$emit('close')
    await flushPromises()
    expect(wrapper.find('.temperature-history').attributes('data-open')).toBe('false')
  })

  it('opens the level history for the level that was tapped', async () => {
    const wrapper = mountDiagram()

    await wrapper.find('.diagram-level--fuel').trigger('click')
    await flushPromises()

    const dialog = wrapper.find('.level-history')
    expect(dialog.attributes('data-open')).toBe('true')
    expect(dialog.attributes('data-level')).toBe('fuel')
  })

  it('closes a dialog it opened and keeps it mounted for the fade-out', async () => {
    const wrapper = mountDiagram()
    await wrapper.find('.tyre-label').trigger('click')
    await flushPromises()

    wrapper.findComponent({ name: 'tyre-history' }).vm.$emit('close')
    await flushPromises()

    expect(wrapper.find('.tyre-history').attributes('data-open')).toBe('false')
  })
})

describe('CarDiagram while plugged in', () => {
  const charge = (values: Partial<ChargingNow> = {}): ChargingNow => ({
    state: 'charging',
    title: 'Charging now',
    socPercent: 62,
    targetPercent: 80,
    progress: 0.6,
    power: { value: '6.8', unit: 'kW' },
    kind: 'AC',
    remaining: '1h 33m',
    readyAt: '19:55',
    added: null,
    range: null,
    session: null,
    storedKwh: null,
    bmsChargeStatus: null,
    ...values,
  })
  const plugged = (values: Partial<ChargingNow> = {}) => ({
    evSocPercent: 62,
    chargerConnected: true,
    isCharging: values.state === undefined || values.state === 'charging',
    charge: charge(values),
  })

  it('draws the charge ring around the car, with the charge in words above it', () => {
    const wrapper = mountDiagram(plugged())
    expect(wrapper.find('.charge-ring').exists()).toBe(true)
    expect(wrapper.find('.charge-readout').exists()).toBe(true)
  })

  it('has no charge ring while the car is not plugged in', () => {
    const wrapper = mountDiagram({ evSocPercent: 62 })
    expect(wrapper.find('.charge-ring').exists()).toBe(false)
    expect(wrapper.find('.charge-readout').exists()).toBe(false)
  })

  it('shows the target after the battery level while there is a way to go', () => {
    const wrapper = mountDiagram(plugged())
    expect(wrapper.find('.diagram-level--battery .diagram-level__target').text()).toBe('80%')
  })

  it('drops the target from a battery already at it', () => {
    const wrapper = mountDiagram(plugged({ socPercent: 80 }))
    expect(wrapper.find('.diagram-level__target').exists()).toBe(false)
  })

  it('drops the target once the charge is complete', () => {
    const wrapper = mountDiagram(plugged({ state: 'complete', power: null }))
    expect(wrapper.find('.diagram-level__target').exists()).toBe(false)
  })

  it.each(['charging', 'complete', 'idle'] as const)(
    'colours the cable, the battery and the charge ring for %s',
    (state) => {
      const wrapper = mountDiagram(plugged({ state }))
      expect(wrapper.find('.tyre-car-wrap').classes()).toContain(`tyre-car-wrap--charge-${state}`)
    },
  )

  it('keeps green for a charge and blue for a cable without the charge state (edit mode)', () => {
    const charging = mountDiagram({ evSocPercent: 62, chargerConnected: true, isCharging: true })
    expect(charging.find('.tyre-car-wrap').classes()).toContain('tyre-car-wrap--charge-charging')
    expect(charging.find('.charge-ring').exists()).toBe(false)

    const plugged = mountDiagram({ evSocPercent: 62, chargerConnected: true, isCharging: false })
    expect(plugged.find('.tyre-car-wrap').classes()).toContain('tyre-car-wrap--charge-complete')
  })

  it('shows the temperatures the car reports, on a plate while it drives', async () => {
    const wrapper = mountDiagram()
    expect(wrapper.find('.diagram-temperature').exists()).toBe(false)

    await wrapper.setProps({ interiorTemperature: 21, exteriorTemperature: 14 })
    expect(wrapper.findAll('.diagram-temperature')).toHaveLength(2)
    expect(wrapper.find('.tyre-car-wrap--moving').exists()).toBe(false)

    await wrapper.setProps({ speed: 30 })
    expect(wrapper.find('.tyre-car-wrap--moving .diagram-temperature').exists()).toBe(true)
  })

  it('keeps the outside temperature, as a dash, when the car did not measure it', () => {
    const wrapper = mountDiagram({ exteriorTemperature: null, exteriorUnmeasured: true })
    expect(wrapper.get('.diagram-temperature--exterior').text()).toContain('-')
  })

  it('leaves the temperatures out once they are switched off', () => {
    useDashboardSettingsStore().showTemperatures = false
    const wrapper = mountDiagram({ interiorTemperature: 21, exteriorTemperature: 14 })
    expect(wrapper.find('.diagram-temperature').exists()).toBe(false)
  })

  it('gives the diagram to the speedometer and the road while the car moves', () => {
    const wrapper = mountDiagram({ ...plugged(), speed: 30 })
    expect(wrapper.find('.speed-gauge').exists()).toBe(true)
    expect(wrapper.find('.charge-ring').exists()).toBe(false)
    expect(wrapper.find('.charge-readout').exists()).toBe(false)
  })
})
