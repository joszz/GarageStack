import { beforeEach, describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import { useUiSettingsStore } from '@/stores/settingsUi'
import TemperatureReadouts from '../carDiagram/TemperatureReadouts.vue'

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

function mountReadouts(
  interior: number | null,
  exterior: number | null,
  exteriorUnmeasured?: boolean,
) {
  return mount(TemperatureReadouts, {
    props: { interior, exterior, exteriorUnmeasured },
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
  })
}

type Wrapper = ReturnType<typeof mountReadouts>
const readings = (wrapper: Wrapper) =>
  wrapper
    .findAll('.diagram-temperature')
    .map((el) => ['label', 'value'].map((part) => el.get(`.diagram-temperature__${part}`).text()))
    .map((parts) => parts.join(' '))
const freezing = (wrapper: Wrapper) => wrapper.find('.diagram-temperature--freezing').exists()

beforeEach(() => setActivePinia(createPinia()))

describe('TemperatureReadouts', () => {
  it('shows the temperature inside and outside in whole degrees', () => {
    expect(readings(mountReadouts(21, 14.4))).toStrictEqual(['Inside 21 °C', 'Outside 14 °C'])
  })

  it('leaves out what the car does not report, but not zero degrees', () => {
    expect(readings(mountReadouts(null, 0))).toStrictEqual(['Outside 0 °C'])
    expect(readings(mountReadouts(0, null))).toStrictEqual(['Inside 0 °C'])
    expect(readings(mountReadouts(null, null))).toStrictEqual([])
  })

  it('shows a dash outside when the car sent one it did not measure', () => {
    const wrapper = mountReadouts(21, null, true)

    expect(readings(wrapper)).toStrictEqual(['Inside 21 °C', 'Outside -No reading'])
    // The dash is for the eye, the words for a screen reader.
    expect(
      wrapper
        .get('.diagram-temperature--exterior .diagram-temperature__value [aria-hidden]')
        .text(),
    ).toBe('-')
    expect(wrapper.get('.diagram-temperature--exterior .visually-hidden').text()).toBe('No reading')
    expect(freezing(wrapper)).toBe(false)
  })

  it('opens the history from either reading, each named with what it shows', async () => {
    const wrapper = mountReadouts(21, null, true)
    const buttons = wrapper.findAll('button')

    expect(buttons.map((b) => b.attributes('aria-label'))).toStrictEqual([
      'Inside: 21 °C. Show temperature history',
      'Outside: No reading. Show temperature history',
    ])
    for (const button of buttons) await button.trigger('click')
    expect(wrapper.emitted('select')).toHaveLength(2)
  })

  it('follows the temperature unit', () => {
    useUiSettingsStore().units.temperature = 'fahrenheit'
    expect(readings(mountReadouts(20, -10))).toStrictEqual(['Inside 68 °F', 'Outside 14 °F'])
  })

  it('marks freezing weather outside, going by the degrees it shows', () => {
    const icon = (wrapper: Wrapper) =>
      wrapper.get('.diagram-temperature--exterior font-awesome-icon-stub').attributes('icon')

    expect(freezing(mountReadouts(20, 2.4))).toBe(true)
    expect(icon(mountReadouts(20, 2.4))).toBe('snowflake')
    expect(freezing(mountReadouts(20, 3))).toBe(false)
    expect(icon(mountReadouts(20, 3))).toBe('temperature-low')
  })

  it('does not mark a cold cabin', () => {
    expect(freezing(mountReadouts(-5, null))).toBe(false)
  })
})
