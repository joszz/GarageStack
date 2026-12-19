import { describe, it, expect, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { flushPromises, mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import type { ChargingNow } from '@/composables/useChargingNow'
import ChargeOverlay from '../carDiagram/ChargeOverlay.vue'

// The details chart with Chart.js: a stand-in that says whether it is open.
vi.mock('@/components/ChargingNowModal.vue', () => ({
  default: defineComponent({
    props: { open: Boolean },
    setup: (props) => () => h('div', { class: 'charging-modal', 'data-open': String(props.open) }),
  }),
}))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

function charge(values: Partial<ChargingNow> = {}): ChargingNow {
  return {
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
  }
}

function render(values: Partial<ChargingNow> = {}) {
  return mount(ChargeOverlay, {
    props: { charge: charge(values) },
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
  })
}

describe('ChargeOverlay', () => {
  it('says when the charge will be done, as the gauge has the time left', () => {
    expect(render().find('.charge-line').text()).toBe('Ready at 19:55')
  })

  it('has no line while the car does not say when', () => {
    expect(render({ readyAt: null }).find('.charge-line').exists()).toBe(false)
  })

  it('says what a finished charge added', () => {
    const wrapper = render({
      state: 'complete',
      power: null,
      remaining: null,
      readyAt: null,
      added: { value: '43.0', unit: 'kWh' },
    })
    expect(wrapper.find('.charge-line').text()).toBe('43.0 kWh added')
  })

  it('has no line for a finished charge without a figure for what it added', () => {
    expect(render({ state: 'complete', added: null }).find('.charge-line').exists()).toBe(false)
  })

  it('says it is not charging while plugged in and waiting', () => {
    expect(render({ state: 'idle' }).find('.charge-line').text()).toBe('Not charging')
  })

  it('names the gauge for the state and what it opens', () => {
    expect(render().find('.charge-gauge').attributes('aria-label')).toBe(
      'Charging now, show details',
    )
  })

  it('opens the details from the gauge, mounted closed first', async () => {
    const wrapper = render()
    expect(wrapper.find('.charging-modal').exists()).toBe(false)

    await wrapper.find('.charge-gauge').trigger('click')
    await flushPromises()

    expect(wrapper.find('.charging-modal').attributes('data-open')).toBe('true')
  })

  it('opens the details from the line as well', async () => {
    const wrapper = render()
    await wrapper.find('.charge-line').trigger('click')
    await flushPromises()
    expect(wrapper.find('.charging-modal').attributes('data-open')).toBe('true')
  })
})
