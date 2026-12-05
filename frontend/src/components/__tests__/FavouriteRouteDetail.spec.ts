import { describe, it, expect, beforeEach, vi } from 'vitest'
import { mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import { createPinia, setActivePinia } from 'pinia'
import FavouriteRouteDetail from '../FavouriteRouteDetail.vue'
import en from '@/locales/en.json'
import type { FavouriteRoute } from '@/services/favouriteRoutesApi'
import type { TripLogEntry } from '@/services/tripLogApi'
import type { CounterScale } from '@/utils/energy'
import { favouriteRoute, runSummary } from '@/services/__tests__/favouriteRouteFixtures'
import { logEntry } from '@/services/__tests__/tripLogFixtures'

// The charts draw on canvases jsdom has none of; the composable's figures are what count here.
vi.mock('../StatsChartCard.vue', () => ({
  default: { name: 'StatsChartCard', props: ['title', 'data'], template: '<div class="chart" />' },
}))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
const kwh: CounterScale = { unit: 'kwh', factor: 1 }
const fuel: CounterScale = { unit: 'litres', factor: 1 }

// Oldest first, as the API answers: a 29, a 45 and a 27 minute run, 40 km each by the fixes.
const runs: TripLogEntry[] = [
  logEntry({ id: 1, startedAt: '2026-11-10T09:00:00Z', endedAt: '2026-11-10T09:29:00Z' }),
  logEntry({ id: 3, startedAt: '2026-11-17T09:00:00Z', endedAt: '2026-11-17T09:45:00Z' }),
  logEntry({ id: 2, startedAt: '2026-11-23T09:00:00Z', endedAt: '2026-11-23T09:27:00Z' }),
].map((run) => ({ ...run, odometerStartKm: null, odometerEndKm: null, counterUsed: 240 }))

const summary = runSummary({
  runs: 3,
  typicalSeconds: 29 * 60,
  fastestSeconds: 27 * 60,
  fastestTripId: 2,
  slowestSeconds: 45 * 60,
  slowestTripId: 3,
  typicalDistanceKm: 40,
  counterUsed: 720,
  counterDistanceKm: 120,
})

function mountDetail(
  props: Partial<{
    route: FavouriteRoute
    runs: TripLogEntry[] | null
    runsError: Error | null
    scale: CounterScale
  }> = {},
) {
  return mount(FavouriteRouteDetail, {
    props: {
      route: favouriteRoute({ summary }),
      runs,
      runsLoading: false,
      runsError: null,
      scale: kwh,
      ...props,
    },
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
  })
}

function figure(wrapper: ReturnType<typeof mountDetail>, label: string) {
  return wrapper
    .findAll('.detail-figure')
    .find((f) => f.get('.detail-figure__label').text() === label)
}

describe('FavouriteRouteDetail', () => {
  beforeEach(() => setActivePinia(createPinia()))

  it('shows the usual, fastest and slowest time and the distance, with when each extreme was', () => {
    const wrapper = mountDetail()

    expect(wrapper.get('.list-detail-item__title').text()).toBe('Home to Utrecht')
    expect(figure(wrapper, 'Usually')!.get('.detail-figure__value').text()).toBe('29 min')
    expect(figure(wrapper, 'Fastest')!.get('.detail-figure__value').text()).toBe('27 min')
    expect(figure(wrapper, 'Fastest')!.get('.detail-figure__note').text()).toContain('2026')
    expect(figure(wrapper, 'Slowest')!.get('.detail-figure__value').text()).toBe('45 min')
    expect(figure(wrapper, 'Distance')!.get('.detail-figure__value').text()).toContain('40')
  })

  it("shows what a plain hybrid burned, and leaves a plug-in car's counter out", () => {
    const hybrid = mountDetail({ scale: fuel })
    const plugIn = mountDetail({ scale: kwh })

    // 7.2 L over 120 km.
    expect(figure(hybrid, 'Consumption')!.get('.detail-figure__value').text()).toContain('6.0')
    expect(hybrid.findAll('.chart')).toHaveLength(2)
    expect(figure(plugIn, 'Consumption')).toBeUndefined()
    expect(plugIn.findAll('.chart')).toHaveLength(1)
  })

  it('lists the runs newest first, marking the fastest and the slowest', () => {
    const rows = mountDetail().findAll('.favourite-route-run')

    expect(rows.map((r) => r.get('.favourite-route-run__duration').text())).toEqual([
      '27 min',
      '45 min',
      '29 min',
    ])
    expect(rows[0]!.find('.favourite-route-run__mark--fastest').exists()).toBe(true)
    expect(rows[1]!.find('.favourite-route-run__mark--slowest').exists()).toBe(true)
    expect(rows[2]!.find('.favourite-route-run__mark').exists()).toBe(false)
  })

  it('says so for a route without runs yet', () => {
    const wrapper = mountDetail({
      route: favouriteRoute({ summary: runSummary({ runs: 0, typicalSeconds: null }) }),
      runs: [],
    })

    expect(wrapper.text()).toContain(en.routes.noRuns)
    expect(wrapper.find('.detail-figures').exists()).toBe(false)
  })

  it('offers to try the runs again when they could not be loaded, and to edit the route', async () => {
    const wrapper = mountDetail({ runs: null, runsError: new Error('offline') })

    await wrapper
      .findAll('button')
      .find((b) => b.text() === en.common.retry)!
      .trigger('click')
    await wrapper
      .findAll('button')
      .find((b) => b.text() === 'Edit route')!
      .trigger('click')

    expect(wrapper.emitted('retry')).toHaveLength(1)
    expect(wrapper.emitted('edit')).toHaveLength(1)
  })
})
