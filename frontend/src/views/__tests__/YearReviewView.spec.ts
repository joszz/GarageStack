import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import { createMemoryHistory, createRouter } from 'vue-router'
import en from '@/locales/en.json'
import YearReviewView from '../YearReviewView.vue'
import { useVehicleStore } from '@/stores/vehicle'
import { tripLogApi } from '@/services/tripLogApi'
import { vehicleApi, type Vehicle } from '@/services/vehicleApi'
import { commutePlacesApi } from '@/services/commutePlacesApi'
import { logEntry } from '@/services/__tests__/tripLogFixtures'
import { reviewCardPng, shareOrSave } from '@/utils/yearReviewImage'

vi.mock('@/utils/yearReviewImage', () => ({
  reviewCardPng: vi.fn<() => Promise<Blob | null>>(),
  shareOrSave: vi.fn<() => Promise<void>>(),
}))

// Chart.js draws on a canvas jsdom has none of; the page's own figures are what count here.
vi.mock('@/components/StatsChartCard.vue', () => ({
  default: { name: 'StatsChartCard', props: ['title', 'data'], template: '<div class="chart" />' },
}))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
const VIN = 'FAKEVN00000000001'

function trip(id: number, start: Date, km: number) {
  return logEntry({
    id,
    startedAt: start.toISOString(),
    endedAt: new Date(start.getTime() + 30 * 60_000).toISOString(),
    distanceKm: km,
    odometerStartKm: null,
    odometerEndKm: null,
    endPlace: {
      road: null,
      houseNumber: null,
      city: 'Utrecht',
      postcode: null,
      countryCode: 'NL',
      displayName: null,
    },
  })
}

async function mountView(vehicles = [{ id: 1, vin: VIN } as Vehicle]) {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/', component: { render: () => null } }],
  })
  useVehicleStore().vehicles = vehicles
  const wrapper = mount(YearReviewView, {
    global: {
      plugins: [i18n, router],
      stubs: {
        FontAwesomeIcon: true,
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
  vi.useFakeTimers({ toFake: ['Date'] })
  vi.setSystemTime(new Date(2026, 6, 15, 12))
  vi.spyOn(tripLogApi, 'log').mockResolvedValue([
    trip(1, new Date(2026, 2, 2, 8), 120),
    trip(2, new Date(2026, 2, 3, 8), 30),
  ])
  vi.spyOn(vehicleApi, 'dailyStats').mockResolvedValue([])
  vi.spyOn(commutePlacesApi, 'list').mockResolvedValue([])
})

afterEach(() => {
  vi.useRealTimers()
  vi.restoreAllMocks()
})

describe('YearReviewView', () => {
  it('opens the days of the year under way on today, where they do not fit', async () => {
    vi.spyOn(HTMLElement.prototype, 'scrollWidth', 'get').mockReturnValue(730)
    vi.spyOn(HTMLElement.prototype, 'clientWidth', 'get').mockReturnValue(200)
    const wrapper = await mountView()

    // 1 January 2026 is a Thursday, so 15 July is in the 29th of 53 weeks: that whole week ends at
    // the right edge of the 200 in view.
    const { scrollLeft } = wrapper.find('.year-review__heatmap-scroll').element
    expect(scrollLeft).toBeCloseTo((29 / 53) * 730 - 200, 0)
  })

  it('opens the days of a year gone by at its start', async () => {
    vi.spyOn(HTMLElement.prototype, 'scrollWidth', 'get').mockReturnValue(730)
    vi.spyOn(HTMLElement.prototype, 'clientWidth', 'get').mockReturnValue(200)
    vi.mocked(tripLogApi.log).mockResolvedValue([trip(1, new Date(2025, 2, 2, 8), 120)])
    const wrapper = await mountView()
    await wrapper.find('select').setValue(2025)
    await flushPromises()

    expect(wrapper.find('.year-review__heatmap-scroll').element.scrollLeft).toBe(0)
  })

  it('asks for the year so far and shows what it added up to', async () => {
    const wrapper = await mountView()

    const [, from, to] = vi.mocked(tripLogApi.log).mock.calls[0]!
    expect(new Date(from)).toEqual(new Date(2026, 0, 1))
    expect(new Date(to)).toEqual(new Date(2027, 0, 1))
    // The daily rows stop at today.
    expect(vi.mocked(vehicleApi.dailyStats).mock.calls[0]![2]).toBe('2026-07-15')

    expect(wrapper.text()).toContain(en.yearReview.longestTrip)
    expect(wrapper.text()).toContain('150')
    expect(wrapper.find('.year-review__row').text()).toContain('Utrecht')
    expect(wrapper.find('.year-review__row').text()).toContain('2 visits')
  })

  it('opens in January on the year just ended', async () => {
    vi.setSystemTime(new Date(2027, 0, 5, 12))
    const wrapper = await mountView()
    expect((wrapper.find('select').element as HTMLSelectElement).value).toBe('2026')
  })

  it('asks again for another year, and says when it has no trips', async () => {
    const wrapper = await mountView()
    vi.mocked(tripLogApi.log).mockResolvedValue([])

    await wrapper.find('select').setValue('2025')
    await flushPromises()

    const [, from] = vi.mocked(tripLogApi.log).mock.calls[1]!
    expect(new Date(from)).toEqual(new Date(2025, 0, 1))
    expect(wrapper.find('.empty-state').text()).toContain('No trips in 2025.')
    expect(wrapper.find('.header-stub button').attributes('disabled')).toBeDefined()
  })

  // The first year's answer comes in while the second is still on its way.
  it('waits for the year chosen last, not for one left behind', async () => {
    const answers: ((log: ReturnType<typeof trip>[]) => void)[] = []
    vi.mocked(tripLogApi.log).mockImplementation(
      () => new Promise((resolve) => answers.push(resolve)),
    )
    const wrapper = await mountView()
    await wrapper.find('select').setValue('2025')
    await flushPromises()

    answers[0]!([trip(1, new Date(2026, 2, 2, 8), 120)])
    await flushPromises()
    expect(wrapper.find('.empty-state').exists()).toBe(false)
    expect(wrapper.text()).not.toContain('No trips in 2025.')

    answers[1]!([trip(2, new Date(2025, 2, 2, 8), 345)])
    await flushPromises()
    expect(wrapper.text()).toContain('345')
  })

  it('keeps the failure of a year left behind to itself', async () => {
    let fail!: (reason: Error) => void
    vi.mocked(tripLogApi.log)
      .mockImplementationOnce(() => new Promise((_, reject) => (fail = reject)))
      .mockResolvedValueOnce([trip(2, new Date(2025, 2, 2, 8), 345)])
    const wrapper = await mountView()
    await wrapper.find('select').setValue('2025')
    await flushPromises()

    fail(new Error('API error 500'))
    await flushPromises()

    expect(wrapper.find('[role="alert"]').exists()).toBe(false)
    expect(wrapper.text()).toContain('345')
  })

  it('shares the year as a picture', async () => {
    const png = new Blob(['png'], { type: 'image/png' })
    vi.mocked(reviewCardPng).mockResolvedValue(png)
    const wrapper = await mountView()

    await wrapper.find('.header-stub button').trigger('click')
    await flushPromises()

    const [card] = vi.mocked(reviewCardPng).mock.calls[0]!
    expect(card.year).toBe('2026')
    expect(card.stats).toHaveLength(4)
    expect(card.lines).toContain(`${en.yearReview.topDestination}: Utrecht`)
    expect(shareOrSave).toHaveBeenCalledWith(png, 'garagestack-2026.png', 'Year in review 2026')
  })

  it('says so when the picture cannot be made', async () => {
    vi.mocked(reviewCardPng).mockResolvedValue(null)
    const wrapper = await mountView()

    await wrapper.find('.header-stub button').trigger('click')
    await flushPromises()

    expect(wrapper.find('[role="alert"]').text()).toBe(en.yearReview.shareFailed)
    expect(shareOrSave).not.toHaveBeenCalled()
  })

  // From a bookmark, say: the other pages ask for the cars themselves.
  it('asks for the cars when it is the first page opened', async () => {
    const list = vi
      .spyOn(vehicleApi, 'list')
      .mockResolvedValue([{ id: 1, vin: VIN, model: 'MG4' } as Vehicle])

    const wrapper = await mountView([])

    expect(list).toHaveBeenCalledOnce()
    expect(wrapper.text()).toContain('150')
    expect(wrapper.text()).not.toContain(en.yearReview.empty.replace('{year}', '2026'))
  })

  it('says so when the cars could not be loaded, not that the year had no trips', async () => {
    vi.spyOn(vehicleApi, 'list').mockRejectedValue(new Error('API error 500'))

    const wrapper = await mountView([])

    expect(wrapper.find('[role="alert"]').text()).not.toBe('')
    expect(wrapper.text()).not.toContain(en.yearReview.empty.replace('{year}', '2026'))
  })
})
