import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { reminder } from '@/services/__tests__/reminderFixtures'
import { reminderApi } from '@/services/reminderApi'
import { useRemindersStore } from '../reminders'

vi.mock('@/services/reminderApi', () => ({
  reminderApi: {
    list: vi.fn<typeof reminderApi.list>(),
    create: vi.fn<typeof reminderApi.create>(),
    update: vi.fn<typeof reminderApi.update>(),
    delete: vi.fn<typeof reminderApi.delete>(),
    done: vi.fn<typeof reminderApi.done>(),
  },
}))

const api = vi.mocked(reminderApi)
const VIN = 'FAKEVN00000000001'
const insurance = reminder({ id: 1, dueOn: '2027-03-01' })
const tyres = reminder({ id: 2, name: 'Winter tyres on', dueOn: '2027-04-01', repeatMonths: null })

async function loaded() {
  api.list.mockResolvedValue([insurance, tyres])
  const store = useRemindersStore()
  await store.fetchReminders(VIN)
  return store
}

const ids = (store: ReturnType<typeof useRemindersStore>) => store.reminders.map((r) => r.id)

beforeEach(() => {
  setActivePinia(createPinia())
  vi.clearAllMocks()
})

describe('reminders store', () => {
  it('keeps them soonest first, also after a new one and a new date', async () => {
    const store = await loaded()
    api.create.mockResolvedValue(reminder({ id: 3, dueOn: '2027-01-01' }))
    await store.save(VIN, null, reminder({ dueOn: '2027-01-01' }))
    expect(ids(store)).toEqual([3, 1, 2])

    api.update.mockResolvedValue({ ...insurance, dueOn: '2027-05-01' })
    await store.save(VIN, 1, { ...insurance, dueOn: '2027-05-01' })
    expect(ids(store)).toEqual([3, 2, 1])
  })

  it('moves a repeating one on once it is done, and drops any other', async () => {
    const store = await loaded()
    api.done.mockResolvedValueOnce({ next: { ...insurance, dueOn: '2028-03-01' } })
    await store.complete(VIN, 1)
    expect(store.reminders.map((r) => r.dueOn)).toEqual(['2027-04-01', '2028-03-01'])

    api.done.mockResolvedValueOnce({ next: null })
    await store.complete(VIN, 2)
    expect(ids(store)).toEqual([1])
  })

  it('keeps one that could not be deleted, with the reason', async () => {
    const store = await loaded()
    api.delete.mockRejectedValue(new Error('no answer'))

    await store.remove(VIN, 1)

    expect(ids(store)).toEqual([1, 2])
    expect(store.actionError?.message).toBe('no answer')
  })
})
