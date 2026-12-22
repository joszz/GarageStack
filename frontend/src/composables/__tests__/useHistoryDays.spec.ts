import { describe, it, expect, vi, beforeEach } from 'vitest'
import { defineComponent, h, nextTick, ref } from 'vue'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import type { DailyStat, Vehicle } from '@/services/vehicleApi'
import { useVehicleStore } from '@/stores/vehicle'
import { HISTORY_DAYS, recentDailyStats, useHistoryDays } from '../useHistoryDays'

const api = vi.hoisted(() => ({
  dailyStats: vi.fn<(vin: string, from: string, to: string, tz: string) => Promise<DailyStat[]>>(),
}))
vi.mock('@/services/vehicleApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/services/vehicleApi')>()
  return { ...actual, vehicleApi: { ...actual.vehicleApi, dailyStats: api.dailyStats } }
})

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

const day = (date: string): DailyStat => ({ date }) as DailyStat

type Load = (vin: string) => Promise<{ days: DailyStat[] }>

function mountHistory(load: Load) {
  const open = ref(false)
  let history!: ReturnType<typeof useHistoryDays<{ days: DailyStat[] }>>
  mount(
    defineComponent({
      setup() {
        history = useHistoryDays(
          () => open.value,
          load,
          (loaded) => loaded.days,
        )
        return () => h('div')
      },
    }),
    { global: { plugins: [i18n] } },
  )
  return { open, history }
}

describe('useHistoryDays', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    useVehicleStore().vehicles = [{ id: 1, vin: 'FAKEVN00000000001' } as Vehicle]
    api.dailyStats.mockReset().mockResolvedValue([])
  })

  it('asks for the last month up to today', async () => {
    await recentDailyStats('FAKEVN00000000001')

    const [vin, from, to] = api.dailyStats.mock.calls[0]!
    expect(vin).toBe('FAKEVN00000000001')
    const span =
      (new Date(`${to}T00:00:00`).getTime() - new Date(`${from}T00:00:00`).getTime()) / 864e5
    expect(Math.round(span)).toBe(HISTORY_DAYS - 1)
  })

  it('reads the car on screen each time the dialog opens, and only then', async () => {
    const load = vi.fn<Load>(() => Promise.resolve({ days: [day('2026-12-01')] }))
    const { open, history } = mountHistory(load)
    await flushPromises()
    expect(load).not.toHaveBeenCalled()
    expect(history.data.value).toBeNull()
    expect(history.days.value).toEqual([])

    open.value = true
    await flushPromises()
    expect(load).toHaveBeenCalledWith('FAKEVN00000000001')
    expect(history.days.value).toEqual([day('2026-12-01')])
    expect(history.buckets.value).toHaveLength(1)

    open.value = false
    await nextTick()
    open.value = true
    await flushPromises()
    expect(load).toHaveBeenCalledTimes(2)
  })

  it('reads nothing without a car', async () => {
    useVehicleStore().vehicles = []
    const load = vi.fn<Load>(() => Promise.resolve({ days: [] }))
    const { open } = mountHistory(load)

    open.value = true
    await flushPromises()
    expect(load).not.toHaveBeenCalled()
  })

  it('says why the read failed', async () => {
    const { open, history } = mountHistory(() => Promise.reject(new Error('offline')))

    open.value = true
    await flushPromises()
    expect(history.loading.value).toBe(false)
    expect(history.loadError.value).toBeTruthy()
    expect(history.data.value).toBeNull()
  })
})
