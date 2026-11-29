import { describe, it, expect, beforeEach } from 'vitest'
import { defineComponent, h } from 'vue'
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import { useSeatHeating } from '@/composables/useSeatHeating'
import { useVehicleStore } from '@/stores/vehicle'
import type { Vehicle } from '@/services/vehicleApi'

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

function seatHeating() {
  let result!: ReturnType<typeof useSeatHeating>
  mount(
    defineComponent({
      setup() {
        result = useSeatHeating()
        return () => h('div')
      },
    }),
    { global: { plugins: [i18n] } },
  )
  return result
}

function carWithSeats(seatHeatingMaxLevel: number) {
  useVehicleStore().vehicles = [{ vin: 'FAKEVN00000000001', seatHeatingMaxLevel } as Vehicle]
}

describe('useSeatHeating', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
  })

  it('offers every level before the car is known', () => {
    const seat = seatHeating()

    expect(seat.maxLevel.value).toBe(3)
    expect(seat.labels.value).toEqual(['Off', 'Low', 'Medium', 'High'])
  })

  it('names on/off heating off and on, and holds a higher level to on', () => {
    carWithSeats(1)
    const seat = seatHeating()

    expect(seat.labels.value).toEqual(['Off', 'On'])
    expect(seat.text(1)).toBe('On')
    expect(seat.fit(3)).toBe(1)
    expect(seat.fit(null)).toBe(0)
  })

  it('switches nothing where MG offers no remote seat heating, but still names a reported level', () => {
    carWithSeats(0)
    const seat = seatHeating()

    expect(seat.switchable.value).toBe(false)
    expect(seat.text(2)).toBe('Medium')
  })
})
