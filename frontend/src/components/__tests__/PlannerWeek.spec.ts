import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import { schedule } from '@/services/__tests__/climateScheduleFixtures'
import { weatherApi, type WeatherDay } from '@/services/weatherApi'
import { buildAgenda, type AgendaEntry } from '@/utils/agenda'
import PlannerWeek from '../PlannerWeek.vue'

vi.mock('@/services/weatherApi', () => ({
  weatherApi: { week: vi.fn<(vin: string) => Promise<WeatherDay[]>>() },
}))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
const NOW = new Date(2026, 11, 24, 9, 0)

const work = schedule({
  id: 1,
  name: 'Work',
  days: [],
  nextRunUtc: new Date(2026, 11, 25, 7, 30).toISOString(),
})
const agenda = () =>
  buildAgenda({ schedules: [work], items: [], reminders: [], apkExpiresOn: null }, NOW)

function day(overrides: Partial<WeatherDay> = {}): WeatherDay {
  return {
    date: '2026-12-24',
    minTemperatureC: 3.4,
    maxTemperatureC: 9.2,
    precipitationMm: 0,
    precipitationProbability: 10,
    ...overrides,
  }
}

async function mountWeek(entries: AgendaEntry[] = []) {
  const wrapper = mount(PlannerWeek, {
    props: { vin: 'FAKEVN00000000001', entries, schedules: [] },
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
  })
  await flushPromises()
  return wrapper
}

beforeEach(() => {
  setActivePinia(createPinia())
  vi.useFakeTimers({ toFake: ['Date'] })
  vi.setSystemTime(NOW)
  vi.mocked(weatherApi.week).mockResolvedValue([])
})

afterEach(() => vi.useRealTimers())

describe('PlannerWeek', () => {
  it('stays away without a forecast or anything planned', async () => {
    expect((await mountWeek()).find('.planner-week').exists()).toBe(false)
  })

  it('shows a run on its day, and opens its schedule', async () => {
    const wrapper = await mountWeek(agenda())
    const days = wrapper.findAll('.planner-week__day')

    expect(days).toHaveLength(7)
    const run = days[1]!.get('button')
    expect(run.text()).toBe('07:30')
    expect(run.attributes('aria-label')).toBe('Work, 07:30')
    await run.trigger('click')
    expect(wrapper.emitted('select')![0]).toEqual([expect.objectContaining({ schedule: work })])
  })

  it('shows the forecast, with frost and rain marked on the days that have them', async () => {
    vi.mocked(weatherApi.week).mockResolvedValue([
      day(),
      day({ date: '2026-12-25', minTemperatureC: -2.6, precipitationProbability: 80 }),
    ])

    const wrapper = await mountWeek()
    const [today, tomorrow, after] = wrapper.findAll('.planner-week__day')

    expect(today!.get('.planner-week__weather').text()).toBe('9°3°')
    expect(today!.find('.planner-week__sign').exists()).toBe(false)
    expect(
      tomorrow!.findAll('.planner-week__sign').map((sign) => sign.attributes('aria-label')),
    ).toEqual([en.planner.frost, '80% chance of rain'])
    expect(after!.find('.planner-week__weather').exists()).toBe(false)
    expect(wrapper.text()).toContain('Open-Meteo')
  })

  it('does without the forecast when it cannot be had', async () => {
    vi.mocked(weatherApi.week).mockRejectedValue(new Error('no answer'))

    const wrapper = await mountWeek(agenda())

    expect(wrapper.find('.planner-week__event').exists()).toBe(true)
    expect(wrapper.text()).not.toContain('Open-Meteo')
  })
})
