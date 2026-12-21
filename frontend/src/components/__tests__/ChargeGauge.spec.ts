import { describe, it, expect } from 'vitest'
import { mount } from '@vue/test-utils'
import type { ChargingNow } from '@/composables/useChargingNow'
import ChargeGauge from '../carDiagram/ChargeGauge.vue'
import { DIAL_ARC_LENGTH, WIDE_DIAL_ARC_LENGTH } from '../carDiagram/gaugeDial'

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
  return mount(ChargeGauge, {
    props: { charge: charge(values), label: 'Charging now, show details' },
    global: {
      stubs: { FontAwesomeIcon: { props: ['icon'], template: '<i :data-icon="icon" />' } },
    },
  })
}

describe('ChargeGauge', () => {
  it('fills the arc by how far the battery is towards where the charge stops', () => {
    const progress = render().find('.charge-gauge__progress')
    expect(Number(progress.attributes('stroke-dashoffset'))).toBeCloseTo(DIAL_ARC_LENGTH * 0.4)
  })

  it('fills the whole arc for a charge that is done', () => {
    const progress = render({ state: 'complete', progress: 1 }).find('.charge-gauge__progress')
    expect(Number(progress.attributes('stroke-dashoffset'))).toBeCloseTo(0)
  })

  it('leaves the arc empty when the car reports no level', () => {
    expect(render({ progress: null }).find('.charge-gauge__progress').exists()).toBe(false)
  })

  it('puts the time left in the middle, with the power and the kind of charge under it', () => {
    const wrapper = render()
    expect(wrapper.find('.charge-gauge__value').text()).toBe('1h 33m')
    expect(wrapper.find('.charge-gauge__value').classes()).toContain('charge-gauge__value--long')
    expect(wrapper.find('.charge-gauge__unit').text()).toBe('6.8 kW')
    expect(wrapper.find('.charge-gauge__kind').text()).toBe('AC')
    expect(wrapper.find('.charge-gauge__icon').exists()).toBe(false)
  })

  it('puts the power in the middle when the car gives no time left', () => {
    const wrapper = render({ remaining: null })
    expect(wrapper.find('.charge-gauge__value').text()).toBe('6.8')
    expect(wrapper.find('.charge-gauge__value').classes()).not.toContain(
      'charge-gauge__value--long',
    )
    expect(wrapper.find('.charge-gauge__unit').text()).toBe('kW')
  })

  it('leaves the kind out when it is not known', () => {
    expect(render({ kind: null }).find('.charge-gauge__kind').exists()).toBe(false)
  })

  it.each([
    ['complete', 'check'],
    ['idle', 'hourglass-half'],
    ['charging', 'bolt'],
  ] as const)('shows an icon for %s without a time or a power', (state, icon) => {
    const wrapper = render({ state, power: null, remaining: null })
    expect(wrapper.find('.charge-gauge__value').exists()).toBe(false)
    expect(wrapper.find('.charge-gauge__icon').attributes('data-icon')).toBe(icon)
  })

  describe('the wide dial a phone shows', () => {
    it('fills the half circle by the same share as the corner dial', () => {
      const progress = render().find('.charge-gauge__progress--wide')
      expect(Number(progress.attributes('stroke-dashoffset'))).toBeCloseTo(
        WIDE_DIAL_ARC_LENGTH * 0.4,
      )
    })

    it('puts the time left in it, with the power and the kind of charge on one line', () => {
      const wrapper = render()
      expect(wrapper.find('.charge-gauge__value--wide').text()).toBe('1h 33m')
      expect(wrapper.find('.charge-gauge__unit--wide').text()).toBe('6.8 kW \u00b7 AC')
    })

    it('puts the power alone in it when the car gives no time left', () => {
      const wrapper = render({ remaining: null })
      expect(wrapper.find('.charge-gauge__value--wide').text()).toBe('6.8')
      expect(wrapper.find('.charge-gauge__unit--wide').text()).toBe('kW \u00b7 AC')
    })

    it('has no text, and no arc fill without a level, for a car that gives neither', () => {
      const wrapper = render({
        state: 'complete',
        power: null,
        remaining: null,
        kind: null,
        progress: null,
      })
      expect(wrapper.find('.charge-gauge__value--wide').exists()).toBe(false)
      expect(wrapper.find('.charge-gauge__unit--wide').exists()).toBe(false)
      expect(wrapper.find('.charge-gauge__progress--wide').exists()).toBe(false)
    })
  })

  it('is a button named for what it opens', async () => {
    const wrapper = render()
    const button = wrapper.find('button')
    expect(button.attributes('aria-label')).toBe('Charging now, show details')
    await button.trigger('click')
    expect(wrapper.emitted('select')).toHaveLength(1)
  })
})
