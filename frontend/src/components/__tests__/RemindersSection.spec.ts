import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { enableAutoUnmount, flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import { reminder } from '@/services/__tests__/reminderFixtures'
import { reminderApi, type Reminder } from '@/services/reminderApi'
import type { Vehicle } from '@/services/vehicleApi'
import { useVehicleStore } from '@/stores/vehicle'
import RemindersSection from '../RemindersSection.vue'

vi.mock('@/services/reminderApi', () => ({
  reminderApi: {
    list: vi.fn<typeof reminderApi.list>(),
    create: vi.fn<typeof reminderApi.create>(),
    done: vi.fn<typeof reminderApi.done>(),
    delete: vi.fn<typeof reminderApi.delete>(),
  },
}))

const api = vi.mocked(reminderApi)
const VIN = 'FAKEVN00000000001'
const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

enableAutoUnmount(afterEach)

async function mountWith(reminders: Reminder[]) {
  api.list.mockResolvedValue(reminders)
  const vehicles = useVehicleStore()
  vehicles.vehicles = [{ id: 1, vin: VIN } as Vehicle]
  vi.spyOn(vehicles, 'fetchVehicles').mockResolvedValue()
  const wrapper = mount(RemindersSection, {
    // The save button submits the form it stands outside of, which takes a page around them.
    attachTo: document.body,
    global: {
      plugins: [i18n],
      stubs: {
        FontAwesomeIcon: true,
        DetailModal: {
          props: ['open'],
          template: '<div v-if="open" class="dialog"><slot /><slot name="footer" /></div>',
        },
      },
    },
  })
  await flushPromises()
  return wrapper
}

type Wrapper = Awaited<ReturnType<typeof mountWith>>
const button = (wrapper: Wrapper, text: string) =>
  wrapper.findAll('.dialog button').find((b) => b.text() === text)!

beforeEach(() => {
  setActivePinia(createPinia())
  vi.clearAllMocks()
  vi.useFakeTimers({ toFake: ['Date'] })
  vi.setSystemTime(new Date(2026, 11, 24, 9))
})

afterEach(() => vi.useRealTimers())

describe('RemindersSection', () => {
  it('says how far off each is and how it repeats, with one gone by standing out', async () => {
    const wrapper = await mountWith([
      reminder({ id: 1, dueOn: '2026-12-25', repeatMonths: 12, notes: 'Compare prices' }),
      reminder({ id: 2, dueOn: '2026-12-20', repeatMonths: null }),
    ])
    const [late, soon] = wrapper.findAll('.planner-row')

    expect(late!.classes()).toContain('planner-row--warns')
    expect(soon!.classes()).not.toContain('planner-row--warns')
    expect(soon!.text()).toContain('Tomorrow · Every 12 months')
    expect(soon!.text()).toContain('Compare prices')
  })

  it('makes one from the form, once it says what and when', async () => {
    const wrapper = await mountWith([])
    expect(wrapper.text()).toContain(en.reminders.empty)
    ;(wrapper.vm as unknown as { openAdd: () => void }).openAdd()
    await flushPromises()

    await button(wrapper, en.reminders.form.save).trigger('click')
    expect(wrapper.get('[role="alert"]').text()).toBe(en.reminders.form.nameRequired)
    await wrapper.get('#reminder-name').setValue(' Winter tyres on ')
    await button(wrapper, en.reminders.form.save).trigger('click')
    expect(wrapper.get('[role="alert"]').text()).toBe(en.reminders.form.dateRequired)

    await wrapper.get('#reminder-date').setValue('2027-01-05')
    api.create.mockResolvedValue(
      reminder({ id: 9, name: 'Winter tyres on', dueOn: '2027-01-05', repeatMonths: null }),
    )
    await button(wrapper, en.reminders.form.save).trigger('click')
    await flushPromises()

    expect(api.create).toHaveBeenCalledWith(VIN, {
      name: 'Winter tyres on',
      dueOn: '2027-01-05',
      notes: null,
      repeatMonths: null,
    })
    expect(wrapper.find('.dialog').exists()).toBe(false)
    expect(wrapper.get('.planner-row').text()).toContain('Winter tyres on')
  })

  it('ticks one off, and stays open with the reason when that fails', async () => {
    const wrapper = await mountWith([reminder({ dueOn: '2026-12-24', repeatMonths: null })])
    await wrapper.get('.planner-row__main').trigger('click')

    api.done.mockRejectedValueOnce(new Error('no answer'))
    await button(wrapper, en.reminders.done).trigger('click')
    await flushPromises()
    expect(wrapper.find('.dialog [role="alert"]').exists()).toBe(true)

    api.done.mockResolvedValueOnce({ next: null })
    await button(wrapper, en.reminders.done).trigger('click')
    await flushPromises()
    expect(wrapper.find('.dialog').exists()).toBe(false)
    expect(wrapper.find('.planner-row').exists()).toBe(false)
  })

  it('asks again before it deletes one', async () => {
    const wrapper = await mountWith([reminder()])
    await wrapper.get('.planner-row__main').trigger('click')
    api.delete.mockResolvedValue(undefined as never)

    await button(wrapper, en.reminders.delete).trigger('click')
    expect(api.delete).not.toHaveBeenCalled()
    await button(wrapper, en.reminders.confirmDelete).trigger('click')
    await flushPromises()

    expect(api.delete).toHaveBeenCalledWith(VIN, 1)
    expect(wrapper.text()).toContain(en.reminders.empty)
  })
})
