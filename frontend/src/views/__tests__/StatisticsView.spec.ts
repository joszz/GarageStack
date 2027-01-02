import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { defineComponent, h } from 'vue'
import { enableAutoUnmount, flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia, type Pinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en'
import StatisticsView from '../StatisticsView.vue'
import {
  vehicleApi,
  type ChargeSession,
  type DailyStat,
  type TelemetrySnapshot,
  type TripSummary,
  type Vehicle,
  type VehicleAggregateStats,
} from '@/services/vehicleApi'
import { ApiError } from '@/services/apiCore'
import { visitedPlacesApi } from '@/services/visitedPlacesApi'
import { visitedPlace } from '@/services/__tests__/visitedPlaceFixtures'
import { useCommutePlacesStore } from '@/stores/commutePlaces'
import { useVehicleStore } from '@/stores/vehicle'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { useDashboardSettingsStore } from '@/stores/settingsDashboard'
import { LONG_PRESS_MS } from '@/composables/useLongPress'

vi.mock('@/services/vehicleApi', () => ({
  vehicleApi: {
    list: vi.fn<() => Promise<Vehicle[]>>(),
    status: vi.fn<() => Promise<TelemetrySnapshot | null>>(),
    config: vi.fn<() => Promise<Record<string, string>>>(),
    dailyStats: vi.fn<() => Promise<DailyStat[]>>(),
    tripSummaries: vi.fn<() => Promise<TripSummary[]>>(),
    stats: vi.fn<() => Promise<VehicleAggregateStats>>(),
    chargeSessions: vi.fn<() => Promise<ChargeSession[]>>(),
  },
}))

vi.mock('@/services/visitedPlacesApi', () => ({
  visitedPlacesApi: { list: vi.fn<typeof visitedPlacesApi.list>() },
}))

// The dialog behind the places card has tests of its own; here it is what it was handed.
vi.mock('@/components/VisitedPlacesModal.vue', () => ({
  __esModule: true,
  default: defineComponent({
    name: 'VisitedPlacesModal',
    props: ['open', 'vin', 'period', 'periodLabel', 'periodPlaces'],
    setup: () => () => h('div'),
  }),
}))

// Loaded only as edit mode opens; see DashboardView.spec.ts.
vi.mock('@/components/EditableCardGrid.vue', () => ({
  __esModule: true,
  default: { template: '<div class="card-grid" />' },
}))

// A car that has not reported yet: the API answers 204, which the client returns as undefined.
const noStatus = undefined as unknown as TelemetrySnapshot

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
const insights = en.statistics.insights

enableAutoUnmount(afterEach)

function car(vehicleType: Vehicle['vehicleType']): Vehicle {
  return { id: 1, vin: 'FAKEVN00000000001', vehicleType } as Vehicle
}

function trip(overrides: Partial<TripSummary>): TripSummary {
  return {
    index: 0,
    id: 1,
    startedAt: '2026-10-10T07:00:00Z',
    endedAt: '2026-10-10T07:30:00Z',
    distanceKm: 10,
    pointCount: 50,
    endLatitude: 52.09,
    endLongitude: 5.12,
    maxSpeedKmh: null,
    avgMovingSpeedKmh: null,
    movingSpeedSamples: 0,
    ...overrides,
  }
}

// Three trips, two of them ending at the same place.
const trips = [
  trip({ index: 0, id: 1, distanceKm: 12 }),
  trip({ index: 1, id: 2, distanceKm: 30, endLatitude: 52.37, endLongitude: 4.9 }),
  trip({ index: 2, id: 3, distanceKm: 18 }),
]

const parked = { recordedAt: '2026-10-19T10:00:00Z', batteryVoltage: 12.6 } as TelemetrySnapshot

async function mountView() {
  const wrapper = mount(StatisticsView, {
    global: {
      plugins: [i18n, pinia],
      stubs: {
        FontAwesomeIcon: true,
        PeriodFilterPanel: true,
        StatsChartCard: true,
        StatsMonthTable: { template: '<div class="month-table" />' },
        CardInfoWrap: { template: '<div><slot /></div>' },
      },
    },
  })
  await flushPromises()
  return wrapper
}

// Each insight card shown, by its label, with its value and unit as the card's tooltip has them.
function shownInsights(wrapper: Awaited<ReturnType<typeof mountView>>) {
  return Object.fromEntries(
    wrapper
      .findAll('.status-card')
      .map((card) => [
        card.find('.status-card__label').text(),
        card.find('.status-card__value').attributes('title'),
      ]),
  )
}

type View = Awaited<ReturnType<typeof mountView>>

const buttonNamed = (wrapper: View, name: string) =>
  wrapper.findAll('button').find((b) => b.text() === name)!

async function editLayout(wrapper: View) {
  await buttonNamed(wrapper, en.dashboard.editLayout).trigger('click')
  await vi.dynamicImportSettled()
  await flushPromises()
}

async function doneEditing(wrapper: View) {
  await buttonNamed(wrapper, en.dashboard.doneEditing).trigger('click')
  await flushPromises()
}

// Handed to the mount and to every store the test reads, rather than left to the active pinia,
// which a busy test run has been seen to switch between a mount and its assertions.
let pinia: Pinia

describe('StatisticsView', () => {
  beforeEach(() => {
    localStorage.clear()
    pinia = createPinia()
    setActivePinia(pinia)
    vi.clearAllMocks()
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-10-19T12:00:00Z'))
    vi.mocked(vehicleApi.list).mockResolvedValue([car('hev')])
    vi.mocked(vehicleApi.status).mockResolvedValue(parked)
    vi.mocked(vehicleApi.config).mockResolvedValue({})
    vi.mocked(vehicleApi.dailyStats).mockResolvedValue([])
    vi.mocked(vehicleApi.tripSummaries).mockResolvedValue(trips)
    vi.mocked(vehicleApi.stats).mockResolvedValue({
      climateUsagePct: 25,
      climateOnSnapshots: 1,
      totalClimateSnapshots: 4,
    })
    vi.mocked(vehicleApi.chargeSessions).mockResolvedValue([])
    vi.mocked(visitedPlacesApi.list).mockResolvedValue([
      visitedPlace(),
      visitedPlace({ latestTripId: 2 }),
    ])
  })

  afterEach(() => {
    vi.useRealTimers()
  })

  // The last 30 days are the 30 before today, and today.
  // Where the figures come from and how the charts group the days.
  it('explains the page behind its info button', async () => {
    const wrapper = await mountView()

    expect(wrapper.findComponent({ name: 'ViewHeader' }).props('subtitle')).toBe(
      en.statistics.subtitle,
    )
  })

  it('loads the last 30 days for the car', async () => {
    await mountView()

    const [vin, from, to] = vi.mocked(vehicleApi.dailyStats).mock.calls[0]!
    expect(vin).toBe('FAKEVN00000000001')
    expect(from).toBe('2026-09-19')
    expect(to).toBe('2026-10-19')
    const [, fromIso, toIso] = vi.mocked(vehicleApi.tripSummaries).mock.calls[0]!
    expect(vehicleApi.stats).toHaveBeenCalledWith('FAKEVN00000000001', fromIso, toIso)
    expect(vehicleApi.status).toHaveBeenCalledWith('FAKEVN00000000001')
    expect(vehicleApi.config).toHaveBeenCalledWith('FAKEVN00000000001')
  })

  it("sums the period's trips into its insights", async () => {
    const wrapper = await mountView()

    const shown = shownInsights(wrapper)
    expect(shown[insights.distanceInRange]).toBe('60.0 km')
    expect(shown[insights.avgTripLength]).toBe('20.0 km')
    expect(shown[insights.climateUsage]).toBe('25%')
    expect(shown[insights.parkingLocations]).toBe('2')
    expect(shown[insights.batteryVoltageTrend]).toBe('12.6 V')
  })

  // Written as every other number is, not as JavaScript prints it.
  it("writes the 12 V battery's change with its sign and two decimals", async () => {
    vi.mocked(vehicleApi.dailyStats).mockResolvedValue([
      { date: '2026-10-17', batteryVoltageLow: 12.6 } as DailyStat,
      { date: '2026-10-18', batteryVoltageLow: 12.2 } as DailyStat,
    ])

    expect(shownInsights(await mountView())[insights.batteryVoltageTrend]).toBe('−0.40 V')
  })

  it('leaves out the electric share for a car without a plug', async () => {
    const wrapper = await mountView()

    expect(shownInsights(wrapper)).not.toHaveProperty(insights.electricShare)
  })

  it("shows a plug-in hybrid's electric share of today's driving", async () => {
    vi.mocked(vehicleApi.list).mockResolvedValue([car('phev')])
    vi.mocked(vehicleApi.status).mockResolvedValue({
      ...parked,
      mileageOfTheDay: 40,
      mileageSinceLastCharge: 30,
    } as TelemetrySnapshot)

    const wrapper = await mountView()

    expect(shownInsights(wrapper)[insights.electricShare]).toBe('75%')
  })

  it.each([
    ['since the last charge', { mileageSinceLastChargeCalculated: true }],
    ['of today', { mileageOfTheDayCalculated: true }],
  ])('leaves out the electric share when the distance %s was worked out', async (_, calculated) => {
    vi.mocked(vehicleApi.list).mockResolvedValue([car('phev')])
    vi.mocked(vehicleApi.status).mockResolvedValue({
      ...parked,
      mileageOfTheDay: 40,
      mileageSinceLastCharge: 30,
      ...calculated,
    } as TelemetrySnapshot)

    const wrapper = await mountView()

    expect(shownInsights(wrapper)[insights.electricShare]).not.toBe('75%')
  })

  // What the charges of the period say: the card values come off utils/chargeStatistics, which has
  // its own tests, so these look at what the page asks for and which cars it shows them to.
  describe("the insights from the period's charges", () => {
    // Four charges 180 km apart, each ending at 90 % and the next starting from 40 %: 50 % of the
    // battery per 180 km, which is 360 km on a full one.
    function charge(index: number): ChargeSession {
      const day = String(10 + index)
      return {
        startedAt: `2026-10-${day}T20:00:00Z`,
        endedAt: `2026-10-${day}T23:00:00Z`,
        startSocPercent: 40,
        endSocPercent: 90,
        chargingType: 'AC',
        odometerKm: 1000 + 180 * index,
        latitude: null,
        longitude: null,
        startBatteryKwh: null,
        endBatteryKwh: null,
        batteryEnergyGainedKwh: null,
        maxPowerKw: 7,
      }
    }
    const fourCharges = [0, 1, 2, 3].map(charge)

    it("asks for the period's charges for a car that can plug in", async () => {
      vi.mocked(vehicleApi.list).mockResolvedValue([car('bev')])

      await mountView()

      const [vin, from, to] = vi.mocked(vehicleApi.chargeSessions).mock.calls[0]!
      const [, tripsFrom] = vi.mocked(vehicleApi.tripSummaries).mock.calls[0]!
      expect(vin).toBe('FAKEVN00000000001')
      expect(from).toBe(tripsFrom)
      expect(to).toBeTruthy()
    })

    it('does not ask a plain hybrid, which never charges from a plug', async () => {
      await mountView()

      expect(vehicleApi.chargeSessions).not.toHaveBeenCalled()
    })

    it('shows the range on a full battery, the distance per charge and the usual charge on a BEV', async () => {
      vi.mocked(vehicleApi.list).mockResolvedValue([car('bev')])
      vi.mocked(vehicleApi.chargeSessions).mockResolvedValue(fourCharges)

      const shown = shownInsights(await mountView())

      expect(shown[insights.fullBatteryRange]).toBe('360.0 km')
      expect(shown[insights.distancePerCharge]).toBe('180.0 km')
      expect(shown[insights.chargeHabit]).toBe('40% → 90%')
    })

    it('leaves the range on a full battery to a BEV: a plug-in hybrid covers petrol kilometres too', async () => {
      vi.mocked(vehicleApi.list).mockResolvedValue([car('phev')])
      vi.mocked(vehicleApi.chargeSessions).mockResolvedValue(fourCharges)

      const shown = shownInsights(await mountView())

      expect(shown).not.toHaveProperty(insights.fullBatteryRange)
      expect(shown[insights.distancePerCharge]).toBe('180.0 km')
      expect(shown[insights.chargeHabit]).toBe('40% → 90%')
    })

    it('shows none of them with too few charges to go on', async () => {
      vi.mocked(vehicleApi.list).mockResolvedValue([car('bev')])
      vi.mocked(vehicleApi.chargeSessions).mockResolvedValue(fourCharges.slice(0, 2))

      const shown = shownInsights(await mountView())

      expect(shown).not.toHaveProperty(insights.fullBatteryRange)
      expect(shown).not.toHaveProperty(insights.distancePerCharge)
      expect(shown).not.toHaveProperty(insights.chargeHabit)
    })

    it('still shows the rest of the page when the charges cannot be read', async () => {
      vi.mocked(vehicleApi.list).mockResolvedValue([car('bev')])
      vi.mocked(vehicleApi.chargeSessions).mockRejectedValue(new ApiError(500, '/charge-sessions'))

      const shown = shownInsights(await mountView())

      expect(shown[insights.distanceInRange]).toBe('60.0 km')
      expect(shown).not.toHaveProperty(insights.distancePerCharge)
    })
  })

  it("opens the places of the page's own period, and asks for them again when a place changes", async () => {
    const wrapper = await mountView()
    const dialog = wrapper.findComponent({ name: 'VisitedPlacesModal' })
    const [, asked] = vi.mocked(visitedPlacesApi.list).mock.calls[0]!
    expect(dialog.props('open')).toBe(false)

    await wrapper.find('.status-card--clickable').trigger('click')

    expect(dialog.props('open')).toBe(true)
    expect(dialog.props('period')).toEqual(asked)
    expect(dialog.props('periodPlaces')).toHaveLength(2)

    vi.mocked(visitedPlacesApi.list).mockResolvedValue([visitedPlace()])
    useCommutePlacesStore(pinia).revision++
    await flushPromises()
    expect(dialog.props('periodPlaces')).toHaveLength(1)
  })

  it('leaves only the places card empty when they cannot be read', async () => {
    vi.mocked(visitedPlacesApi.list).mockRejectedValue(new ApiError(500, '/visited-places'))

    const shown = shownInsights(await mountView())

    expect(shown[insights.distanceInRange]).toBe('60.0 km')
    expect(shown[insights.parkingLocations]).not.toBe('2')
  })

  it('loads the new days when the period changes, with a month table for a long one', async () => {
    const wrapper = await mountView()
    expect(wrapper.find('.month-table').exists()).toBe(false)
    vi.mocked(vehicleApi.dailyStats).mockClear()

    useUiSettingsStore(pinia).statsPeriod = { preset: 'last90', from: null, to: null }
    await flushPromises()

    const [, from, to] = vi.mocked(vehicleApi.dailyStats).mock.calls[0]!
    expect(from).toBe('2026-07-21')
    expect(to).toBe('2026-10-19')
    expect(wrapper.find('.month-table').exists()).toBe(true)
  })

  it('keeps the month table while the layout is edited, where it can be hidden', async () => {
    useUiSettingsStore(pinia).statsPeriod = { preset: 'last90', from: null, to: null }
    const wrapper = await mountView()

    await editLayout(wrapper)
    expect(wrapper.find('.stats-months-slot .month-table').exists()).toBe(true)

    await wrapper.find('.stats-months-slot .card-slot__badge').trigger('click')
    expect(wrapper.find('.stats-months-slot .month-table').exists()).toBe(false)
    expect(wrapper.find('.stats-months-slot').text()).toContain(en.statistics.months.title)
    expect(useDashboardSettingsStore(pinia).showStatsMonths).toBe(false)

    await doneEditing(wrapper)
    expect(wrapper.find('.month-table').exists()).toBe(false)
  })

  it('says while editing that the month table needs a period of more than a month', async () => {
    const wrapper = await mountView()

    await editLayout(wrapper)

    expect(wrapper.find('.stats-months-slot').text()).toContain(
      en.statistics.months.needsLongerPeriod,
    )
  })

  it('shows the month table again when the layout is reset', async () => {
    useUiSettingsStore(pinia).statsPeriod = { preset: 'last90', from: null, to: null }
    useDashboardSettingsStore(pinia).showStatsMonths = false
    const wrapper = await mountView()
    expect(wrapper.find('.month-table').exists()).toBe(false)

    await editLayout(wrapper)
    await buttonNamed(wrapper, en.dashboard.resetLayoutShort).trigger('click')
    await doneEditing(wrapper)

    expect(wrapper.find('.month-table').exists()).toBe(true)
  })

  it('starts editing the layout when a finger rests on an insight, as on a phone', async () => {
    const wrapper = await mountView()

    vi.useFakeTimers({ toFake: ['Date', 'setTimeout', 'clearTimeout'] })
    wrapper
      .find('.status-card')
      .element.dispatchEvent(
        new PointerEvent('pointerdown', { bubbles: true, isPrimary: true, pointerType: 'touch' }),
      )
    vi.advanceTimersByTime(LONG_PRESS_MS)
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-10-19T12:00:00Z'))
    await vi.dynamicImportSettled()
    await flushPromises()

    expect(wrapper.text()).toContain(en.dashboard.doneEditing)
    expect(wrapper.find('.stats-months-slot').exists()).toBe(true)
  })

  it('loads again once a trip ends', async () => {
    await mountView()
    vi.mocked(vehicleApi.tripSummaries).mockClear()

    useVehicleStore(pinia).notifyTripCompleted()
    await flushPromises()

    expect(vehicleApi.tripSummaries).toHaveBeenCalledOnce()
  })

  it('says there is no data yet for a car that has reported nothing', async () => {
    vi.mocked(vehicleApi.status).mockResolvedValue(noStatus)
    vi.mocked(vehicleApi.tripSummaries).mockResolvedValue([])

    const wrapper = await mountView()

    expect(wrapper.find('.empty-state').text()).toBe(en.dashboard.noData)
    expect(wrapper.find('.status-card').exists()).toBe(false)
  })

  it('says something went wrong when the days cannot be loaded', async () => {
    vi.mocked(vehicleApi.status).mockResolvedValue(noStatus)
    vi.mocked(vehicleApi.tripSummaries).mockResolvedValue([])
    vi.mocked(vehicleApi.dailyStats).mockRejectedValue(new ApiError(500, '/daily-stats'))

    const wrapper = await mountView()

    expect(wrapper.find('.empty-state[role="alert"]').exists()).toBe(true)
  })

  it('keeps the period picked last when the answer for the one before comes later', async () => {
    const climate = (climateUsagePct: number) => ({
      climateUsagePct,
      climateOnSnapshots: 1,
      totalClimateSnapshots: 4,
    })
    let answerFirst: (stats: VehicleAggregateStats) => void = () => {}
    vi.mocked(vehicleApi.stats)
      .mockReturnValueOnce(new Promise((resolve) => (answerFirst = resolve)))
      .mockResolvedValueOnce(climate(40))
    const wrapper = await mountView()
    useUiSettingsStore(pinia).statsPeriod = { preset: 'last7', from: null, to: null }
    await flushPromises()

    answerFirst(climate(10))
    await flushPromises()

    expect(shownInsights(wrapper)[insights.climateUsage]).toBe('40%')
  })

  it('leaves only the climate card empty when its figures cannot be had', async () => {
    vi.mocked(vehicleApi.stats).mockRejectedValue(new ApiError(500, '/stats'))

    const shown = shownInsights(await mountView())

    expect(shown[insights.avgTripLength]).toBe('20.0 km')
    expect(shown[insights.climateUsage]).not.toContain('%')
  })
})
