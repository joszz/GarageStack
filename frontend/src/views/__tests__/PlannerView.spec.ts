import { beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent } from 'vue'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import { createMemoryHistory, createRouter } from 'vue-router'
import en from '@/locales/en.json'
import PlannerView from '../PlannerView.vue'
import { useMaintenanceStore } from '@/stores/maintenance'
import { useClimateSchedulesStore } from '@/stores/climateSchedules'
import { maintenanceItem } from '@/services/__tests__/maintenanceFixtures'
import { schedule } from '@/services/__tests__/climateScheduleFixtures'
import { rdwApi, type RdwStatus } from '@/services/rdwApi'
import { rdwInfo, recall } from '@/services/__tests__/rdwFixtures'
import { useVehicleStore } from '@/stores/vehicle'
import type { Vehicle } from '@/services/vehicleApi'

vi.mock('@/services/rdwApi', () => ({
  rdwApi: { get: vi.fn<() => Promise<RdwStatus>>() },
}))

vi.mock('@/services/featuresApi', () => ({
  featuresApi: { get: () => Promise.resolve({ rdw: true, weather: true }) },
}))

vi.mock('@/services/weatherApi', () => ({
  weatherApi: { week: () => Promise.resolve([]) },
}))

const opened = vi.hoisted(() => ({
  edit: vi.fn<(s: unknown) => void>(),
  detail: vi.fn<(i: unknown) => void>(),
  addSchedule: vi.fn<() => void>(),
  addItem: vi.fn<() => void>(),
  editReminder: vi.fn<(r: unknown) => void>(),
  addReminder: vi.fn<() => void>(),
}))

// The sections load and keep their own (their own specs); here they only record what the agenda opens.
vi.mock('@/components/ClimateScheduleSection.vue', async () => {
  const { defineComponent: define, h } = await import('vue')
  return {
    default: define({
      setup(_, { expose }) {
        expose({ openEdit: opened.edit, openAdd: opened.addSchedule })
        return () => h('section', { class: 'climate-stub' })
      },
    }),
  }
})
vi.mock('@/components/MaintenanceSection.vue', async () => {
  const { defineComponent: define, h } = await import('vue')
  return {
    default: define({
      setup(_, { expose }) {
        expose({ openDetail: opened.detail, openAdd: opened.addItem })
        return () => h('section', { class: 'maintenance-stub' })
      },
    }),
  }
})
vi.mock('@/components/RemindersSection.vue', async () => {
  const { defineComponent: define, h } = await import('vue')
  return {
    default: define({
      setup(_, { expose }) {
        expose({ openEdit: opened.editReminder, openAdd: opened.addReminder })
        return () => h('section', { class: 'reminders-stub' })
      },
    }),
  }
})

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

async function mountView(path = '/planner') {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/planner', component: defineComponent({ render: () => null }) }],
  })
  await router.push(path)
  const wrapper = mount(PlannerView, {
    attachTo: document.body,
    global: {
      plugins: [i18n, router],
      stubs: {
        FontAwesomeIcon: true,
        // The header's buttons, as the page puts them there.
        ViewHeader: { template: '<header class="header-stub"><slot name="actions" /></header>' },
      },
    },
  })
  await flushPromises()
  return wrapper
}

beforeEach(() => {
  setActivePinia(createPinia())
  vi.clearAllMocks()
  vi.mocked(rdwApi.get).mockResolvedValue({ licensePlate: null, info: null })
})

describe('PlannerView', () => {
  it('holds the agenda with the climate schedules and the maintenance', async () => {
    const wrapper = await mountView()

    expect(wrapper.find('.planner-agenda').exists()).toBe(true)
    expect(wrapper.find('.climate-stub').exists()).toBe(true)
    expect(wrapper.find('.maintenance-stub').exists()).toBe(true)
  })

  it('lists what the sections hold, and opens each where it is kept', async () => {
    const wrapper = await mountView()
    const work = schedule({ id: 1, name: 'Work', nextRunUtc: '2099-01-01T06:30:00Z' })
    const oil = maintenanceItem({
      id: 2,
      name: 'Oil',
      dueStatus: 'overdue',
      nextDueDate: '2026-01-01',
    })
    useClimateSchedulesStore().schedules = [work]
    useMaintenanceStore().items = [oil]
    await flushPromises()

    const [oilRow, workRow] = wrapper.findAll('.planner-agenda__entry button')
    await oilRow!.trigger('click')
    await workRow!.trigger('click')

    expect(opened.detail).toHaveBeenCalledWith(oil)
    expect(opened.edit).toHaveBeenCalledWith(work)
  })

  it('shows the registration of a car with a plate, which its APK in the agenda opens', async () => {
    vi.mocked(rdwApi.get).mockResolvedValue({ licensePlate: 'HPK98B', info: rdwInfo() })
    const wrapper = await mountView()
    expect(wrapper.find('#registration').exists()).toBe(false)

    useVehicleStore().vehicles = [{ id: 1, vin: 'FAKEVN00000000001' } as Vehicle]
    await flushPromises()
    const apk = wrapper.get('.planner-agenda__entry')
    expect(apk.text()).toContain('HPK-98-B')
    await apk.get('button').trigger('click')

    expect(wrapper.find('#registration').exists()).toBe(true)
    expect(document.querySelector('[role="dialog"]')?.textContent).toContain(recall().repair)
    wrapper.unmount()
  })

  // Where every page keeps its buttons: in the header, and on a phone in the top bar.
  it('adds a schedule, an item or a reminder from the header, once a car is known', async () => {
    const wrapper = await mountView()
    const [schedule, item, reminder] = wrapper.findAll('.header-stub button')
    expect(schedule!.attributes('disabled')).toBeDefined()
    expect(item!.attributes('disabled')).toBeDefined()

    useVehicleStore().vehicles = [{ id: 1, vin: 'FAKEVN00000000001' } as Vehicle]
    await flushPromises()
    await schedule!.trigger('click')
    await item!.trigger('click')
    await reminder!.trigger('click')

    expect(schedule!.text()).toBe(en.climateSchedules.addSchedule)
    expect(item!.text()).toBe(en.maintenance.addItem)
    expect(opened.addSchedule).toHaveBeenCalledOnce()
    expect(opened.addItem).toHaveBeenCalledOnce()
    expect(reminder!.text()).toBe(en.reminders.add)
    expect(opened.addReminder).toHaveBeenCalledOnce()
  })
})
