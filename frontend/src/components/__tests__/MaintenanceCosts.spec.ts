import { describe, it, expect, beforeEach, vi, afterEach } from 'vitest'
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import MaintenanceCosts from '../MaintenanceCosts.vue'
import type { MaintenanceCost } from '@/services/maintenanceApi'
import { useUiSettingsStore } from '@/stores/settingsUi'

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

function cost(performedAt: string, amount: number): MaintenanceCost {
  return { maintenanceItemId: 1, itemName: 'Oil change', performedAt, cost: amount }
}

function mountCard(costs: MaintenanceCost[]) {
  return mount(MaintenanceCosts, {
    props: { costs },
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
  })
}

describe('MaintenanceCosts', () => {
  beforeEach(() => {
    localStorage.clear()
    setActivePinia(createPinia())
    vi.useFakeTimers({ now: new Date(2026, 10, 23, 12) })
  })
  afterEach(() => vi.useRealTimers())

  it("shows this year's costs, last year's and the total", () => {
    useUiSettingsStore().currency = 'EUR'
    const wrapper = mountCard([
      cost('2026-03-01T00:00:00', 89.95),
      cost('2025-06-01T00:00:00', 118.75),
      cost('2021-06-01T00:00:00', 685),
    ])

    const { thisYear, lastYear, allTime } = en.maintenance.costs
    expect(wrapper.findAll('dt').map((dt) => dt.text())).toEqual([thisYear, lastYear, allTime])
    expect(wrapper.findAll('dd').map((dd) => dd.text())).toEqual(['€89.95', '€118.75', '€893.70'])
  })

  it('shows nothing before a service has a cost', () => {
    expect(mountCard([]).find('dl').exists()).toBe(false)
  })
})
