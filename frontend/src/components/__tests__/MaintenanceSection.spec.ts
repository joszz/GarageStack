import { describe, it, expect, vi, beforeEach } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import MaintenanceItemDetailModal from '../MaintenanceItemDetailModal.vue'
import MaintenanceItemFormModal from '../MaintenanceItemFormModal.vue'
import MaintenanceSection from '../MaintenanceSection.vue'
import { maintenanceApi, type MaintenanceItem } from '@/services/maintenanceApi'
import { vehicleApi, type Vehicle } from '@/services/vehicleApi'
import { maintenanceItem } from '@/services/__tests__/maintenanceFixtures'

vi.mock('@/services/maintenanceApi', () => ({
  maintenanceApi: { list: vi.fn<() => Promise<MaintenanceItem[]>>() },
}))

vi.mock('@/services/vehicleApi', () => ({
  vehicleApi: { list: vi.fn<() => Promise<Vehicle[]>>() },
}))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

const car = { id: 1, vin: 'FAKEVN00000000001', vehicleType: 'bev' } as Vehicle

async function mountView() {
  const wrapper = mount(MaintenanceSection, {
    global: {
      plugins: [i18n],
      stubs: {
        FontAwesomeIcon: true,
        MaintenanceItemFormModal: true,
        MaintenanceItemDetailModal: true,
      },
    },
  })
  await flushPromises()
  return wrapper
}

describe('MaintenanceSection', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
    vi.mocked(vehicleApi.list).mockResolvedValue([car])
    vi.mocked(maintenanceApi.list).mockResolvedValue([])
  })

  it("loads the car's items, the most urgent first", async () => {
    vi.mocked(maintenanceApi.list).mockResolvedValue([
      maintenanceItem({ id: 1, name: 'Tyres', dueStatus: 'ok' }),
      maintenanceItem({ id: 2, name: 'Oil', dueStatus: 'overdue' }),
      maintenanceItem({ id: 3, name: 'Brakes', dueStatus: 'dueSoon' }),
    ])

    const wrapper = await mountView()

    expect(maintenanceApi.list).toHaveBeenCalledWith('FAKEVN00000000001')
    const { overdue, dueSoon, ok } = en.maintenance.status
    expect(
      wrapper
        .findAll('.planner-row')
        .map((row) => [row.get('.planner-row__title').text(), row.get('.badge').text()]),
    ).toEqual([
      ['Oil', overdue],
      ['Brakes', dueSoon],
      ['Tyres', ok],
    ])
  })

  it('draws how much of an interval has passed, and says what one not tracked yet needs', async () => {
    vi.mocked(maintenanceApi.list).mockResolvedValue([
      maintenanceItem({ id: 1, dueStatus: 'ok', kmRemaining: 7500, nextDueOdometerKm: 25500 }),
      maintenanceItem({ id: 2, dueStatus: 'unknown' }),
    ])

    const [tracked, untracked] = (await mountView()).findAll('.planner-row')

    expect(tracked!.get('progress').attributes('value')).toBe('0.25')
    expect(tracked!.text()).toContain('Next due: 25,500 km')
    expect(untracked!.find('progress').exists()).toBe(false)
    expect(untracked!.text()).toContain(en.maintenance.startCounting)
  })

  it('says around when an item due by distance comes due', async () => {
    vi.mocked(maintenanceApi.list).mockResolvedValue([
      maintenanceItem({ id: 1, nextDueOdometerKm: 25500, expectedDueDate: '2027-02-10' }),
    ])

    expect((await mountView()).get('.planner-row').text()).toMatch(/around .*2027/)
  })

  it("opens an item's history from its row", async () => {
    const oil = maintenanceItem({ id: 2, name: 'Oil' })
    vi.mocked(maintenanceApi.list).mockResolvedValue([oil])
    const wrapper = await mountView()

    await wrapper.get('.planner-row__main').trigger('click')

    expect(wrapper.getComponent(MaintenanceItemDetailModal).props()).toMatchObject({
      open: true,
      item: oil,
    })
  })

  it('says so when there are no items yet', async () => {
    const wrapper = await mountView()

    expect(wrapper.text()).toContain(en.maintenance.empty)
  })

  it('suggests services while there are few items, and opens the form with the one chosen', async () => {
    const wrapper = await mountView()
    const chip = wrapper
      .findAll('.toggle-chip')
      .find((c) => c.text() === en.maintenance.suggestions.wipers)!

    await chip.trigger('click')

    expect(wrapper.getComponent(MaintenanceItemFormModal).props()).toMatchObject({
      open: true,
      item: null,
      suggestedName: en.maintenance.suggestions.wipers,
    })
  })

  it('stops suggesting in the panel once the car has a list', async () => {
    vi.mocked(maintenanceApi.list).mockResolvedValue(
      [1, 2, 3].map((id) => maintenanceItem({ id, name: `Item ${id}` })),
    )

    expect((await mountView()).find('.toggle-chip').exists()).toBe(false)
  })

  it('says why the list could not be loaded', async () => {
    vi.mocked(maintenanceApi.list).mockRejectedValue(new TypeError('Failed to fetch'))

    const wrapper = await mountView()

    expect(wrapper.text()).toContain(en.errors.offline)
  })

  // Without a car there is nothing to load, and no form to open (the add button is the planner's).
  it('loads nothing before a car is known', async () => {
    vi.mocked(vehicleApi.list).mockResolvedValue([])

    const wrapper = await mountView()

    expect(maintenanceApi.list).not.toHaveBeenCalled()
    expect(wrapper.findComponent({ name: 'MaintenanceItemFormModal' }).exists()).toBe(false)
  })
})
