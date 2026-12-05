import { describe, it, expect, beforeEach, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import type { VehicleSettings } from '@/services/vehicleApi'
import { useVehicleStore } from '@/stores/vehicle'
import Battery12vCard from '../Battery12vCard.vue'

// The dialog the card loads on its first tap, as a stand-in that only says whether it is open: the
// real one, with its chart, can take longer to load than a test waits.
vi.mock('../Battery12vHistoryModal.vue', async () => {
  const { defineComponent, h } = await import('vue')
  return {
    default: defineComponent({
      props: { open: { type: Boolean, required: true } },
      setup: (props) => () => h('div', { class: 'history-stub', 'data-open': String(props.open) }),
    }),
  }
})

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

function mountCard(voltage: number | null) {
  return mount(Battery12vCard, {
    props: { voltage },
    global: {
      plugins: [i18n],
      stubs: { FontAwesomeIcon: true },
    },
  })
}

const card = (wrapper: ReturnType<typeof mountCard>) => wrapper.get('.status-card')

describe('Battery12vCard', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
  })

  it('shows the voltage now, red below the default warning level of 12 V', () => {
    expect(card(mountCard(12.6)).text()).toContain('12.6')
    expect(card(mountCard(12.6)).classes()).toContain('status-card--success')
    expect(card(mountCard(11.8)).classes()).toContain('status-card--danger')
  })

  it("follows the car's own warning level, and turns no colour while that warning is off", () => {
    const store = useVehicleStore()
    store.vehicleSettings = {
      values: { auxBatteryLowVolt: 11.5 },
      defaults: { auxBatteryLowVolt: 12 },
    } as unknown as VehicleSettings
    expect(card(mountCard(11.8)).classes()).toContain('status-card--success')

    store.vehicleSettings = {
      values: { auxBatteryLowVolt: 0 },
      defaults: { auxBatteryLowVolt: 12 },
    } as unknown as VehicleSettings
    expect(card(mountCard(10.5)).classes()).toContain('status-card--success')
  })

  it('opens the last month of the battery on a tap', async () => {
    const wrapper = mountCard(12.4)
    expect(wrapper.find('.history-stub').exists()).toBe(false)

    await card(wrapper).trigger('click')
    await flushPromises()

    expect(wrapper.get('.history-stub').attributes('data-open')).toBe('true')
  })
})
