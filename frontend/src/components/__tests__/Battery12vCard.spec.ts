import { describe, it, expect, beforeEach, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en'
import type { Vehicle } from '@/services/vehicleApi'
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

function mountCard(voltage: number | null, sustained = voltage) {
  return mount(Battery12vCard, {
    props: { voltage, sustained },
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

  const warnAt = (auxBatteryLowVolt: number) => {
    useVehicleStore().vehicles = [{ id: 1, vin: 'FAKEVN00000000001', auxBatteryLowVolt } as Vehicle]
  }

  it('shows the voltage now, and no colour before the car sent one', () => {
    expect(card(mountCard(12.6)).text()).toContain('12.6')
    expect(card(mountCard(null)).attributes('class')).not.toMatch(/--(success|warning|danger)/)
  })

  // 12 V until the car's own level is known.
  it.each([
    [12.6, 'success'],
    [12.0, 'success'],
    [11.9, 'warning'],
    [11.8, 'warning'],
    [11.7, 'danger'],
    [11.2, 'danger'],
  ])('at %s V turns %s', (voltage, variant) => {
    expect(card(mountCard(voltage)).classes()).toContain(`status-card--${variant}`)
  })

  it('goes by the voltage the battery has held, so one dip turns nothing', () => {
    expect(card(mountCard(11.6, 12.0)).classes()).toContain('status-card--success')
    expect(card(mountCard(11.6, 11.9)).classes()).toContain('status-card--warning')
    expect(card(mountCard(11.6, null)).classes()).toContain('status-card--success')
  })

  it("follows the car's own warning level, and turns no colour while that warning is off", () => {
    warnAt(11.5)
    expect(card(mountCard(11.8)).classes()).toContain('status-card--success')
    expect(card(mountCard(11.4)).classes()).toContain('status-card--warning')
    expect(card(mountCard(11.2)).classes()).toContain('status-card--danger')

    warnAt(12.9)
    expect(card(mountCard(12.8)).classes()).toContain('status-card--warning')

    warnAt(0)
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
