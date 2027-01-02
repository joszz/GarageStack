import { describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en'
import CarLightBeams from '../CarLightBeams.vue'

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

function beams(mainBeam: boolean, dippedBeam: boolean) {
  const wrapper = mount(CarLightBeams, {
    props: { mainBeam, dippedBeam },
    global: { plugins: [i18n] },
  })
  return {
    title: wrapper.get('title').text(),
    headlights: wrapper.findAll('.car-light-beam').length,
    main: wrapper.findAll('.car-light-beam--main').length,
    sides: wrapper.findAll('path').length,
  }
}

describe('CarLightBeams', () => {
  it('draws the main beam over the dipped one, and the side lights with either', () => {
    const { mainBeam, dippedBeam, side } = en.vehicle.lights

    expect(beams(true, true)).toEqual({ title: mainBeam, headlights: 2, main: 2, sides: 2 })
    expect(beams(false, true)).toEqual({ title: dippedBeam, headlights: 2, main: 0, sides: 2 })
    expect(beams(false, false)).toEqual({ title: side, headlights: 0, main: 0, sides: 2 })
  })
})
