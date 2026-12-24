import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { reactive } from 'vue'
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import PlannerAgenda from '../PlannerAgenda.vue'
import { buildAgenda, type AgendaEntry } from '@/utils/agenda'
import { maintenanceItem } from '@/services/__tests__/maintenanceFixtures'
import { schedule } from '@/services/__tests__/climateScheduleFixtures'

const connection = vi.hoisted(() => ({ value: null as { reachable: boolean } | null }))
vi.mock('@/composables/useConnection', () => ({ useConnection: () => connection.value }))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

const NOW = new Date(2026, 11, 2, 9, 0)

const ENTRIES = buildAgenda(
  {
    schedules: [schedule({ id: 1, name: 'Work', nextRunUtc: '2026-12-03T06:30:00Z' })],
    items: [
      maintenanceItem({ id: 2, name: 'Oil', dueStatus: 'overdue', nextDueDate: '2026-11-20' }),
      maintenanceItem({ id: 3, name: 'Tyres', dueStatus: 'dueSoon', nextDueOdometerKm: 45000 }),
    ],
    reminders: [],
    apkExpiresOn: '2027-03-01',
  },
  NOW,
)

function mountAgenda(entries: readonly AgendaEntry[] = ENTRIES) {
  return mount(PlannerAgenda, {
    props: { entries, licensePlate: 'AB-123-C' },
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
  })
}

const rows = (wrapper: ReturnType<typeof mountAgenda>) => wrapper.findAll('.planner-agenda__entry')

beforeEach(() => {
  setActivePinia(createPinia())
  connection.value = reactive({ reachable: true })
  // The agenda says "Tomorrow" from the browser's clock.
  vi.useFakeTimers({ toFake: ['Date'] })
  vi.setSystemTime(NOW)
})

afterEach(() => {
  vi.useRealTimers()
})

describe('PlannerAgenda', () => {
  it('says when, what and a line more about each, the overdue marked', () => {
    const [oil, work, apk, tyres] = rows(mountAgenda())

    expect(oil!.classes()).toContain('planner-agenda__entry--overdue')
    expect(oil!.text()).toContain('Oil')
    expect(oil!.text()).toContain('Overdue')
    expect(oil!.get('.planner-agenda__when').text()).toBe('12 days ago')
    expect(work!.get('.planner-row__title').text()).toBe('Work')
    expect(work!.get('.planner-agenda__when').text()).toMatch(/^Tomorrow/)
    expect(apk!.text()).toContain('APK expires')
    expect(apk!.text()).toContain('AB-123-C')
    // The tile holds the day itself, with its year once that is another one.
    expect(work!.get('.planner-row__tile').text()).toBe('3Dec')
    expect(apk!.get('.planner-row__tile').text()).toBe('1Mar 2027')
    expect(apk!.get('.planner-agenda__when').text()).toBe('In 3 months')
    // Due by distance alone: at the odometer reading it comes due at.
    expect(tyres!.get('.planner-agenda__when').text()).toMatch(/^At 45,000/)
  })

  it('opens each where it is kept', async () => {
    const wrapper = mountAgenda()
    const [oil, work, apk] = rows(wrapper)

    for (const row of [oil, work, apk]) await row!.get('.planner-row__main').trigger('click')

    expect(wrapper.emitted('select')!.map(([entry]) => (entry as AgendaEntry).key)).toEqual([
      'maintenance-2',
      'climate-1',
      'apk',
    ])
  })

  it('leaves a schedule closed without the server, which changing it needs', async () => {
    connection.value!.reachable = false
    const wrapper = mountAgenda()
    const work = rows(wrapper)[1]!

    await work.get('.planner-row__main').trigger('click')

    expect(work.find('button').exists()).toBe(false)
    expect(wrapper.emitted('select')).toBeUndefined()
  })

  it('says when a date is only expected, and at which reading', () => {
    const item = maintenanceItem({ nextDueOdometerKm: 45000, expectedDueDate: '2026-12-30' })
    const [row] = rows(
      mountAgenda(
        buildAgenda({ schedules: [], items: [item], reminders: [], apkExpiresOn: null }, NOW),
      ),
    )

    expect(row!.get('.planner-agenda__when').text()).toBe('In 4 weeks')
    expect(row!.text()).toContain('Expected, at 45,000')
  })

  it('says so when nothing is planned', () => {
    expect(mountAgenda([]).text()).toContain(en.planner.nothingComingUp)
  })
})
