import { describe, it, expect, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { flushPromises, mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en'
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
  it('names the charge in words for the state and what it opens', () => {
    expect(render().find('.charge-readout').attributes('aria-label')).toMatch(
      /\. Charging now, show details$/,
    )
  })

  it('opens the details from the charge in words, mounted closed first', async () => {
    const wrapper = render()
    expect(wrapper.find('.charging-modal').exists()).toBe(false)

    await wrapper.find('.charge-readout').trigger('click')
    await flushPromises()

    expect(wrapper.find('.charging-modal').attributes('data-open')).toBe('true')
  })
})
