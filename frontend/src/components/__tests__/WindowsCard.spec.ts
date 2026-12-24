import { describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import pt from '@/locales/pt.json'
import WindowsCard from '../WindowsCard.vue'

function valueIn(locale: 'en' | 'pt', driverWindowOpen: boolean, passengerWindowOpen = false) {
  const i18n = createI18n({ legacy: false, locale, messages: { en, pt } })
  return mount(WindowsCard, {
    props: {
      driverWindowOpen,
      passengerWindowOpen,
      rearLeftWindowOpen: false,
      rearRightWindowOpen: false,
    },
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
  })
    .find('.status-card__value')
    .text()
}

describe('WindowsCard', () => {
  it('says whether the windows are closed, or how many are open', () => {
    expect(valueIn('en', false)).toBe('Closed')
    expect(valueIn('en', true)).toBe('1 open')
  })

  it('makes the state agree with the windows, where a language does', () => {
    expect(valueIn('pt', false)).toBe('Fechadas')
    expect(valueIn('pt', true)).toBe('1 aberta')
    expect(valueIn('pt', true, true)).toBe('2 abertas')
  })
})
