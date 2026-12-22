import { describe, it, expect, vi, beforeEach } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import ClimateScheduleSection from '../ClimateScheduleSection.vue'
import { climateScheduleApi, type ClimateSchedule } from '@/services/climateScheduleApi'
import { vehicleApi, type Vehicle } from '@/services/vehicleApi'
import { schedule } from '@/services/__tests__/climateScheduleFixtures'
import { commutePlacesApi, type CommutePlace } from '@/services/commutePlacesApi'

vi.mock('@/services/climateScheduleApi', () => ({
  climateScheduleApi: { list: vi.fn<() => Promise<ClimateSchedule[]>>() },
}))

vi.mock('@/services/commutePlacesApi', () => ({
  commutePlacesApi: { list: vi.fn<() => Promise<CommutePlace[]>>() },
}))

vi.mock('@/services/vehicleApi', () => ({
  vehicleApi: { list: vi.fn<() => Promise<Vehicle[]>>() },
}))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

const car = { id: 1, vin: 'FAKEVN00000000001', vehicleType: 'bev' } as Vehicle

async function mountView() {
  const wrapper = mount(ClimateScheduleSection, {
    global: {
      plugins: [i18n],
      stubs: {
        FontAwesomeIcon: true,
        ClimateScheduleFormModal: true,
        StatusCard: {
          props: ['label', 'value', 'variant'],
          template:
            '<div class="schedule" :data-variant="variant ?? \'none\'">{{ label }}|{{ value }}</div>',
        },
      },
    },
  })
  await flushPromises()
  return wrapper
}

describe('ClimateScheduleSection', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
    vi.mocked(vehicleApi.list).mockResolvedValue([car])
    vi.mocked(climateScheduleApi.list).mockResolvedValue([])
  })

  it("lists the car's schedules by name and days, with their start time", async () => {
    vi.mocked(climateScheduleApi.list).mockResolvedValue([
      schedule({ name: 'Work', startTime: '07:30' }),
    ])

    const wrapper = await mountView()

    expect(climateScheduleApi.list).toHaveBeenCalledWith('FAKEVN00000000001')
    const row = wrapper.get('.schedule').text()
    expect(row.startsWith('Work · ')).toBe(true)
    expect(row).toContain('07:30')
  })

  it('shows a schedule before leaving as its lead time and place', async () => {
    vi.mocked(climateScheduleApi.list).mockResolvedValue([
      schedule({ departureLeadMinutes: 15, placeId: 3 }),
    ])
    vi.mocked(commutePlacesApi.list).mockResolvedValue([
      { id: 3, kind: 'work', label: 'Office', purpose: null } as CommutePlace,
    ])

    const wrapper = await mountView()

    expect(wrapper.get('.schedule').text()).toContain('|15 min before leaving Office')
  })

  // A schedule whose last run went wrong stands out; one switched off does not compete for it.
  it('marks a schedule whose last run needs a look, and leaves one that is off plain', async () => {
    vi.mocked(climateScheduleApi.list).mockResolvedValue([
      schedule({ id: 1, name: 'Fine', lastRunOutcome: 'started' }),
      schedule({ id: 2, name: 'Refused', lastRunOutcome: 'failed' }),
      schedule({ id: 3, name: 'Off', enabled: false, lastRunOutcome: 'failed' }),
    ])

    const wrapper = await mountView()

    expect(wrapper.findAll('.schedule').map((s) => s.attributes('data-variant'))).toEqual([
      'info',
      'warning',
      'none',
    ])
  })

  it('says so when there are no schedules yet', async () => {
    const wrapper = await mountView()

    expect(wrapper.text()).toContain(en.climateSchedules.empty)
  })

  // Without a car there is nothing to load, and no form to open (the add button is the planner's).
  it('loads nothing before a car is known', async () => {
    vi.mocked(vehicleApi.list).mockResolvedValue([])

    const wrapper = await mountView()

    expect(climateScheduleApi.list).not.toHaveBeenCalled()
    expect(wrapper.findComponent({ name: 'ClimateScheduleFormModal' }).exists()).toBe(false)
  })
})
