import { describe, it, expect, vi, beforeEach } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import ClimateScheduleFormModal from '../ClimateScheduleFormModal.vue'
import ClimateScheduleSection from '../ClimateScheduleSection.vue'
import {
  climateScheduleApi,
  type ClimateSchedule,
  type ClimateScheduleRequest,
} from '@/services/climateScheduleApi'
import { vehicleApi, type Vehicle } from '@/services/vehicleApi'
import { schedule } from '@/services/__tests__/climateScheduleFixtures'
import { commutePlacesApi, type CommutePlace } from '@/services/commutePlacesApi'

vi.mock('@/services/climateScheduleApi', () => ({
  climateScheduleApi: {
    list: vi.fn<() => Promise<ClimateSchedule[]>>(),
    update:
      vi.fn<(vin: string, id: number, body: ClimateScheduleRequest) => Promise<ClimateSchedule>>(),
  },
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
      },
    },
  })
  await flushPromises()
  return wrapper
}

const form = (wrapper: Awaited<ReturnType<typeof mountView>>) =>
  wrapper.getComponent(ClimateScheduleFormModal)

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
    const row = wrapper.get('.planner-row')
    expect(row.get('.planner-row__title').text()).toBe('07:30')
    expect(row.text()).toContain('Work')
    expect(row.get('.weekday-dots').attributes('aria-label')).toBe('Weekdays')
    expect(row.findAll('.weekday-dots__day--on')).toHaveLength(5)
  })

  it('shows a schedule before leaving as its lead time and place', async () => {
    vi.mocked(climateScheduleApi.list).mockResolvedValue([
      schedule({ departureLeadMinutes: 15, placeId: 3 }),
    ])
    vi.mocked(commutePlacesApi.list).mockResolvedValue([
      { id: 3, kind: 'work', label: 'Office', purpose: null } as CommutePlace,
    ])

    const wrapper = await mountView()

    expect(wrapper.get('.planner-row__title').text()).toBe('15 min before leaving Office')
  })

  // A schedule whose last run went wrong stands out; one switched off does not compete for it.
  it('marks a schedule whose last run needs a look, and leaves one that is off plain', async () => {
    vi.mocked(climateScheduleApi.list).mockResolvedValue([
      schedule({ id: 1, name: 'Fine', lastRunOutcome: 'started' }),
      schedule({ id: 2, name: 'Refused', lastRunOutcome: 'failed' }),
      schedule({ id: 3, name: 'Off', enabled: false, lastRunOutcome: 'failed' }),
    ])

    const wrapper = await mountView()

    const rows = wrapper.findAll('.planner-row')
    expect(rows.map((row) => row.find('.badge').exists())).toEqual([false, true, false])
    expect(rows[1]!.get('.badge').text()).toBe(en.climateSchedules.outcome.failed)
    expect(rows.map((row) => row.classes('planner-row--off'))).toEqual([false, false, true])
    expect(wrapper.get('.planner-section__summary').text()).toBe('2 active')
  })

  it('switches a schedule off from its row, without opening it', async () => {
    const work = schedule({ id: 4, name: 'Work' })
    vi.mocked(climateScheduleApi.list).mockResolvedValue([work])
    vi.mocked(climateScheduleApi.update).mockResolvedValue({
      ...work,
      enabled: false,
      nextRunUtc: null,
    })
    const wrapper = await mountView()

    await wrapper.get('[role="switch"]').setValue(false)
    await flushPromises()

    const [vin, id, body] = vi.mocked(climateScheduleApi.update).mock.calls[0]!
    expect([vin, id, body.enabled]).toEqual(['FAKEVN00000000001', 4, false])
    expect(wrapper.get('.planner-row').text()).toContain(en.climateSchedules.off)
    expect(form(wrapper).props('open')).toBe(false)
  })

  it('puts the switch back and says why when the change is refused', async () => {
    vi.mocked(climateScheduleApi.list).mockResolvedValue([schedule()])
    vi.mocked(climateScheduleApi.update).mockRejectedValue(new TypeError('Failed to fetch'))
    const wrapper = await mountView()

    const toggle = wrapper.get<HTMLInputElement>('[role="switch"]')
    await toggle.setValue(false)
    await flushPromises()

    expect(toggle.element.checked).toBe(true)
    expect(wrapper.get('[role="alert"]').text()).toBe(en.errors.offline)
  })

  it('opens a schedule from its row', async () => {
    const work = schedule({ id: 4 })
    vi.mocked(climateScheduleApi.list).mockResolvedValue([work])
    const wrapper = await mountView()

    await wrapper.get('.planner-row__main').trigger('click')

    expect(form(wrapper).props()).toMatchObject({ open: true, schedule: work })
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
