import { beforeEach, describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia, type Pinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import { CAR_DRAWINGS } from '@/assets/cars'
import en from '@/locales/en.json'
import { CAR_MODEL_IDS } from '@/stores/settingsShared'
import { useUiSettingsStore } from '@/stores/settingsUi'
import CarModelPicker from '../CarModelPicker.vue'

let pinia: Pinia

beforeEach(() => {
  localStorage.clear()
  pinia = createPinia()
  setActivePinia(pinia)
})

function render() {
  const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
  return mount(CarModelPicker, {
    global: { plugins: [pinia, i18n], stubs: { FontAwesomeIcon: true } },
  })
}

const pressed = (wrapper: ReturnType<typeof render>) =>
  wrapper.findAll('button.car-model[aria-pressed=true]').map((car) => car.text())

describe('CarModelPicker', () => {
  it('shows every car by its drawing and name, with the current one pressed', () => {
    const wrapper = render()
    const cars = wrapper.findAll('button.car-model')

    expect(cars.map((car) => car.text())).toStrictEqual([
      'Classic',
      'MG4',
      'MG5',
      'MG HS',
      'MG ZS EV',
      'MG Cyberster',
    ])
    expect(cars.map((car) => car.findAll('svg path').length)).toStrictEqual(
      CAR_MODEL_IDS.map((id) => CAR_DRAWINGS[id].markup.split('<path').length - 1),
    )
    expect(pressed(wrapper)).toStrictEqual(['Classic'])
  })

  it('draws the car that is picked from then on', async () => {
    const wrapper = render()

    await wrapper.findAll('button.car-model')[CAR_MODEL_IDS.indexOf('hs')]!.trigger('click')

    expect(useUiSettingsStore(pinia).carModel).toBe('hs')
    expect(pressed(wrapper)).toStrictEqual(['MG HS'])
  })
})
