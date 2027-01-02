import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en'
import type { Vehicle } from '@/services/vehicleApi'
import { climateScheduleApi } from '@/services/climateScheduleApi'
import { schedule } from '@/services/__tests__/climateScheduleFixtures'
import { useClimateSchedulesStore } from '@/stores/climateSchedules'
import { useVehicleStore } from '@/stores/vehicle'
import ClimateScheduleSummaryCard from '../ClimateScheduleSummaryCard.vue'

const push = vi.hoisted(() => vi.fn<(to: { name: string }) => void>())
vi.mock('vue-router', () => ({ useRouter: () => ({ push }) }))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

describe('ClimateScheduleSummaryCard', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    push.mockReset()
    vi.useFakeTimers({ now: new Date(2026, 9, 9, 18), toFake: ['Date'] })
  })
  afterEach(() => {
    vi.restoreAllMocks()
    vi.useRealTimers()
  })

  function cardWith(...schedules: ReturnType<typeof schedule>[]) {
    useClimateSchedulesStore().schedules = schedules
    return mount(ClimateScheduleSummaryCard, {
      global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
    }).get('.status-card')
  }

  it('names the time of the next run first, then its day, and what it sets', () => {
    const card = cardWith(
      schedule({ nextRunUtc: new Date(2026, 9, 12, 7, 30).toISOString(), rearDefroster: true }),
    )

    expect(card.get('.status-card__value').text()).toBe('7:30 · Mon')
    expect(card.attributes('title')).toContain('Monday 07:30 · 21 °C')
    expect(card.classes()).toContain('status-card--info')
  })

  it('leaves the day out for a run later today', () => {
    const card = cardWith(schedule({ nextRunUtc: new Date(2026, 9, 9, 21).toISOString() }))

    expect(card.get('.status-card__value').text()).toBe('21:00')
  })

  it('says so when nothing is planned, and opens the schedules', async () => {
    const card = cardWith(schedule({ enabled: false, nextRunUtc: null }))

    expect(card.get('.status-card__value').text()).toBe(en.climateSchedules.notPlanned)
    expect(card.attributes('title')).toBe(en.climateSchedules.dashboard.add)
    expect(card.classes()).not.toContain('status-card--info')
    await card.trigger('click')
    expect(push).toHaveBeenCalledWith({ name: 'climateSchedules' })
  })

  it("reads the active car's schedules", () => {
    const list = vi.spyOn(climateScheduleApi, 'list').mockResolvedValue([])
    useVehicleStore().vehicles = [{ id: 1, vin: 'FAKEVN00000000001' } as Vehicle]

    cardWith()

    expect(list).toHaveBeenCalledWith('FAKEVN00000000001')
  })
})
