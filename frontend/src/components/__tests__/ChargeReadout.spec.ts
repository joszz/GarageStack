import { describe, it, expect } from 'vitest'
import { mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en'
import type { ChargingNow } from '@/composables/useChargingNow'
import ChargeReadout from '../carDiagram/ChargeReadout.vue'

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

function charge(values: Partial<ChargingNow> = {}): ChargingNow {
  return {
    state: 'charging',
    title: 'Charging now',
    socPercent: 50,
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
  }
}

function render(values: Partial<ChargingNow> = {}) {
  return mount(ChargeReadout, {
    props: { charge: charge(values), label: 'Charging now, show details' },
    global: {
      plugins: [i18n],
      stubs: { FontAwesomeIcon: { props: ['icon'], template: '<i :data-icon="icon" />' } },
    },
  })
}

describe('ChargeReadout', () => {
  it('puts the time left first, with the power, the kind and when it is done under it', () => {
    const wrapper = render()
    expect(wrapper.find('.charge-readout__value').text()).toBe('1h 33m')
    expect(wrapper.find('.charge-readout__details').text()).toContain('6.8 kW \u00b7 AC')
    const ready = wrapper.find('.charge-readout__ready')
    expect(ready.text()).toBe('19:55')
    expect(ready.attributes('title')).toBe('Ready at 19:55')
    expect(wrapper.find('.charge-readout__icon').exists()).toBe(false)
  })

  it('puts the power first when the car gives no time left', () => {
    const wrapper = render({ remaining: null, readyAt: null })
    expect(wrapper.find('.charge-readout__value').text()).toBe('6.8 kW')
    expect(wrapper.find('.charge-readout__details').text()).toBe('AC')
  })

  it('leaves out what is not known', () => {
    const wrapper = render({ kind: null, readyAt: null })
    expect(wrapper.find('.charge-readout__details').text()).toBe('6.8 kW')
    expect(wrapper.find('.charge-readout__ready').exists()).toBe(false)
  })

  it('has no line under the time when there is nothing to put there', () => {
    const wrapper = render({ power: null, kind: null, readyAt: null })
    expect(wrapper.find('.charge-readout__value').text()).toBe('1h 33m')
    expect(wrapper.find('.charge-readout__details').exists()).toBe(false)
  })

  it('says what a finished charge added, under a check', () => {
    const wrapper = render({
      state: 'complete',
      power: null,
      remaining: null,
      readyAt: null,
      added: { value: '43.0', unit: 'kWh' },
    })
    expect(wrapper.find('.charge-readout__icon').attributes('data-icon')).toBe('check')
    expect(wrapper.find('.charge-readout__details').text()).toBe('43.0 kWh added')
  })

  it('says the charge is complete when there is no figure for what it added', () => {
    const wrapper = render({ state: 'complete', power: null, remaining: null, added: null })
    expect(wrapper.find('.charge-readout__icon').attributes('data-icon')).toBe('check')
    expect(wrapper.find('.charge-readout__details').text()).toBe('Charge complete')
    expect(wrapper.find('button').classes()).toContain('charge-readout--stopped')
  })

  it('says it is not charging while plugged in and waiting, with no time to be done', () => {
    const wrapper = render({ state: 'idle', power: null, remaining: null })
    expect(wrapper.find('.charge-readout__icon').attributes('data-icon')).toBe('hourglass-half')
    expect(wrapper.find('.charge-readout__details').text()).toBe('Not charging')
    expect(wrapper.find('.charge-readout__ready').exists()).toBe(false)
  })

  it('shows the bolt for a charge with neither a time nor a power', () => {
    const wrapper = render({ power: null, remaining: null })
    expect(wrapper.find('.charge-readout__icon').attributes('data-icon')).toBe('bolt')
  })

  it('is a button named for what it shows and what it opens', async () => {
    const wrapper = render()
    const button = wrapper.find('button')
    expect(button.attributes('aria-label')).toBe(
      '1h 33m. 6.8 kW \u00b7 AC. Ready at 19:55. Charging now, show details',
    )
    await button.trigger('click')
    expect(wrapper.emitted('select')).toHaveLength(1)
  })
})
