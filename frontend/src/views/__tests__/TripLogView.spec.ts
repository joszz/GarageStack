import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { enableAutoUnmount, flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia, type Pinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en'
import TripLogView from '../TripLogView.vue'
import { tripLogApi, type TripLogEntry } from '@/services/tripLogApi'
import { commutePlacesApi } from '@/services/commutePlacesApi'
import { dawarichApi } from '@/services/dawarichApi'
import { favouriteRoutesApi, type FavouriteRouteRuns } from '@/services/favouriteRoutesApi'
import { favouriteRoute } from '@/services/__tests__/favouriteRouteFixtures'
import { vehicleApi, type Vehicle } from '@/services/vehicleApi'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { useCommutePlacesStore } from '@/stores/commutePlaces'
import { useTripLogStore } from '@/stores/tripLog'
import { logEntry } from '@/services/__tests__/tripLogFixtures'
import { WIDE_MEDIA_QUERY } from '@/utils/viewport'
import { scrollToTheEnd } from '@/__tests__/fakeIntersectionObserver'
import { InlineTeleport } from '@/__tests__/inlineTeleport'

vi.mock('@/services/tripLogApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/services/tripLogApi')>()
  return {
    ...actual,
    tripLogApi: {
      log: vi.fn<typeof actual.tripLogApi.log>(),
      update: vi.fn<typeof actual.tripLogApi.update>(),
      setPurpose: vi.fn<typeof actual.tripLogApi.setPurpose>(),
      setHidden: vi.fn<typeof actual.tripLogApi.setHidden>(),
      setFavourite: vi.fn<typeof actual.tripLogApi.setFavourite>(),
      mergeWithNext: vi.fn<typeof actual.tripLogApi.mergeWithNext>(),
      unjoin: vi.fn<typeof actual.tripLogApi.unjoin>(),
      resolvePlaces: vi.fn<typeof actual.tripLogApi.resolvePlaces>(),
      editor: vi.fn<typeof actual.tripLogApi.editor>(),
    },
  }
})

vi.mock('@/services/commutePlacesApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/services/commutePlacesApi')>()
  return {
    ...actual,
    commutePlacesApi: {
      ...actual.commutePlacesApi,
      list: vi.fn<typeof actual.commutePlacesApi.list>(),
    },
  }
})

vi.mock('@/services/favouriteRoutesApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/services/favouriteRoutesApi')>()
  return {
    ...actual,
    favouriteRoutesApi: {
      ...actual.favouriteRoutesApi,
      list: vi.fn<typeof actual.favouriteRoutesApi.list>(),
      create: vi.fn<typeof actual.favouriteRoutesApi.create>(),
      runs: vi.fn<typeof actual.favouriteRoutesApi.runs>(),
      remove: vi.fn<typeof actual.favouriteRoutesApi.remove>(),
    },
  }
})

vi.mock('@/services/dawarichApi', () => ({
  dawarichApi: { fusion: vi.fn<typeof dawarichApi.fusion>() },
}))

vi.mock('@/services/vehicleApi', () => ({
  vehicleApi: { list: vi.fn<() => Promise<Vehicle[]>>() },
}))

// The page looks up addresses in rounds with pauses between them, and stops when it closes; left
// open, a test's page would carry on asking in the tests after it.
enableAutoUnmount(afterEach)

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
const car = { id: 1, vin: 'FAKEVN00000000001', vehicleType: 'hev' } as Vehicle

// Oldest first, as the API answers; the page lists them newest first.
const trips: TripLogEntry[] = [
  logEntry({ id: 1, startedAt: '2026-10-01T07:00:00Z', purpose: 'business' }),
  logEntry({ id: 2, startedAt: '2026-10-02T07:00:00Z', isHidden: true, notes: 'GPS glitch' }),
  logEntry({ id: 3, startedAt: '2026-10-03T07:00:00Z', purpose: 'private' }),
]

async function mountView() {
  const wrapper = mount(TripLogView, {
    global: {
      plugins: [i18n, pinia],
      stubs: {
        FontAwesomeIcon: true,
        CommutePlacesModal: true,
        TripRouteMap: true,
        StatsChartCard: true,
        RouterLink: true,
        teleport: InlineTeleport,
      },
    },
  })
  await flushPromises()
  return wrapper
}

function listedIds(wrapper: Awaited<ReturnType<typeof mountView>>) {
  return wrapper.findAll('.trip-log-item').map((item) => item.find('.list-row__date').text())
}

function button(wrapper: Awaited<ReturnType<typeof mountView>>, text: string) {
  return wrapper.findAll('button').filter((b) => b.text() === text)
}

// Picks the trip at this place in the list, which opens its detail.
async function pickTrip(wrapper: Awaited<ReturnType<typeof mountView>>, index: number) {
  await wrapper.findAll('.list-row__select')[index]!.trigger('click')
  await flushPromises()
}

// Opens the header's filters dialog, where the period and the hidden trips switch are.
async function openFilters(wrapper: Awaited<ReturnType<typeof mountView>>) {
  await wrapper.get('.toolbar-panel__btn').trigger('click')
  return wrapper.get('[role="dialog"]')
}

// The hidden trips switch's label, in the filters dialog.
function hiddenLabel(wrapper: Awaited<ReturnType<typeof mountView>>) {
  return wrapper
    .findAll('[role="dialog"] .settings-toggle__label')
    .map((label) => label.text())
    .find((text) => text.startsWith('Show'))
}

// A window wide enough for the detail beside the list.
function wideWindow() {
  vi.stubGlobal('matchMedia', (query: string) => ({
    matches: query === WIDE_MEDIA_QUERY,
    media: query,
    addEventListener: () => {},
    removeEventListener: () => {},
  }))
}

// Handed to the mount and to every store the test reads, rather than left to the active pinia,
// which a busy test run has been seen to switch between a mount and its assertions.
let pinia: Pinia

describe('TripLogView', () => {
  beforeEach(() => {
    vi.mocked(dawarichApi.fusion).mockResolvedValue({ paused: null, waitingTrips: 0 })
    // The filters are saved, so one test's choice would otherwise open the next one's page.
    localStorage.clear()
    pinia = createPinia()
    setActivePinia(pinia)
    vi.clearAllMocks()
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-10-19T12:00:00Z'))
    vi.mocked(vehicleApi.list).mockResolvedValue([car])
    vi.mocked(commutePlacesApi.list).mockResolvedValue([])
    vi.mocked(favouriteRoutesApi.list).mockResolvedValue([])
    vi.mocked(tripLogApi.log).mockResolvedValue(trips)
    vi.mocked(tripLogApi.editor).mockResolvedValue({
      id: 1,
      points: [],
      originalPoints: null,
      editedAt: null,
      previousStop: null,
      nextStop: null,
      suggestion: false,
      notBefore: null,
      notAfter: null,
      maxPoints: 2000,
    })
    vi.mocked(tripLogApi.resolvePlaces).mockResolvedValue({
      trips: [],
      available: true,
      hasMore: false,
    })
  })

  afterEach(() => {
    vi.useRealTimers()
    vi.unstubAllGlobals()
  })

  it("loads this month's trips for the car, newest first, without the hidden one", async () => {
    const wrapper = await mountView()

    const [vin, from, to] = vi.mocked(tripLogApi.log).mock.calls[0]!
    expect(vin).toBe(car.vin)
    expect(new Date(from).getMonth()).toBe(9)
    expect(new Date(to).getTime()).toBeGreaterThan(new Date(from).getTime())
    expect(listedIds(wrapper)).toEqual(['Sat, 3 Oct', 'Thu, 1 Oct'])
  })

  it('adds the rows of a long period as the list scrolls, with the totals over all of them', async () => {
    const many = Array.from({ length: 70 }, (_, i) =>
      logEntry({ id: i + 1, startedAt: new Date(Date.UTC(2026, 9, 1, i)).toISOString() }),
    )
    vi.mocked(tripLogApi.log).mockResolvedValue(many)
    const wrapper = await mountView()

    expect(listedIds(wrapper)).toHaveLength(30)
    expect(wrapper.get('.trip-log-totals__all').text()).toContain('70')
    await scrollToTheEnd()
    expect(listedIds(wrapper)).toHaveLength(60)

    // A search starts at the top again; it looks through every trip, also those not listed yet.
    await wrapper.get('.trip-log-search__input').setValue('nowhere at all')
    expect(listedIds(wrapper)).toHaveLength(0)
    await wrapper.get('.trip-log-search__input').setValue('')
    expect(listedIds(wrapper)).toHaveLength(30)
  })

  it('stands skeletons in for the trips and totals until they are in, not an empty period', async () => {
    let answer: (value: TripLogEntry[]) => void = () => {}
    vi.mocked(tripLogApi.log).mockReturnValue(new Promise((resolve) => (answer = resolve)))
    const wrapper = await mountView()

    expect(wrapper.findAll('.list-row-skel').length).toBeGreaterThan(0)
    expect(wrapper.find('.list-detail').attributes('aria-busy')).toBe('true')
    expect(wrapper.find('.empty-state').exists()).toBe(false)
    expect(wrapper.findAll('.trip-log-totals .status-card__value')).toHaveLength(0)

    answer(trips)
    await flushPromises()

    expect(wrapper.find('.list-row-skel').exists()).toBe(false)
    expect(wrapper.find('.list-detail').attributes('aria-busy')).toBe('false')
    expect(listedIds(wrapper)).toHaveLength(2)
    expect(wrapper.findAll('.trip-log-totals .skeleton')).toHaveLength(0)
  })

  it('shows skeletons for another period, beside the list too, but not while the same one reloads', async () => {
    wideWindow()
    const wrapper = await mountView()
    vi.mocked(tripLogApi.log).mockReturnValue(new Promise(() => {}))

    useCommutePlacesStore(pinia).revision++
    await flushPromises()
    expect(wrapper.find('.list-row-skel').exists()).toBe(false)
    expect(listedIds(wrapper)).toHaveLength(2)

    useUiSettingsStore(pinia).tripLogPeriod = { year: 2026, month: 8 }
    await flushPromises()
    expect(wrapper.findAll('.list-row-skel').length).toBeGreaterThan(0)
    expect(listedIds(wrapper)).toHaveLength(0)
    expect(wrapper.find('.list-detail__panel .skeleton').exists()).toBe(true)
    expect(wrapper.find('.trip-log-detail').exists()).toBe(false)
  })

  it('shows the error rather than skeletons when the trips fail to load', async () => {
    vi.mocked(tripLogApi.log).mockRejectedValue(new Error('offline'))
    const wrapper = await mountView()

    expect(wrapper.find('[role="alert"]').exists()).toBe(true)
    expect(wrapper.find('.list-row-skel').exists()).toBe(false)
  })

  it('sums the purposes up in a card that opens their distances in a dialog', async () => {
    const wrapper = await mountView()
    const card = wrapper.get('.trip-log-totals__purposes .status-card')

    // One business and one private trip of the same distance, and nothing left to classify.
    expect(card.get('.status-card__label').text()).toBe(en.tripLog.withPurpose)
    expect(card.get('.status-card__value').text()).toBe('100%')
    expect(card.get('.status-card__segments').attributes('aria-label')).toBe(
      'Business 50% of the distance, Commute 0% of the distance, ' +
        'Private 50% of the distance, Unclassified 0% of the distance',
    )
    expect(card.findAll('.status-card__segment').map((part) => part.classes())).toEqual([
      ['status-card__segment'],
      ['status-card__segment', 'status-card__segment--info'],
      ['status-card__segment', 'status-card__segment--success'],
      ['status-card__segment'],
    ])

    await card.trigger('click')
    const dialog = wrapper.get('[role="dialog"]')
    expect(dialog.get('.detail-modal__title').text()).toBe(en.tripLog.totalsLabel)
    expect(
      dialog.findAll('.trip-log-purpose-card .status-card__label').map((l) => l.text()),
    ).toEqual(['Business (1)', 'Commute (0)', 'Private (1)', 'Unclassified (0)'])
  })

  it('lists the hidden trips once asked to, and counts them on the switch', async () => {
    const wrapper = await mountView()
    const dialog = await openFilters(wrapper)

    expect(hiddenLabel(wrapper)).toBe('Show hidden trip')
    await dialog.get('input[role="switch"]').setValue(true)

    expect(listedIds(wrapper)).toEqual(['Sat, 3 Oct', 'Fri, 2 Oct', 'Thu, 1 Oct'])
    expect(wrapper.find('.trip-log-item--hidden').exists()).toBe(true)
  })

  it('lists only the starred trips once asked to, leaving the totals alone', async () => {
    vi.mocked(tripLogApi.log).mockResolvedValue([
      trips[0]!,
      trips[1]!,
      { ...trips[2]!, isFavourite: true },
    ])
    const wrapper = await mountView()
    const totalsBefore = wrapper.get('.trip-log-totals').text()
    expect(wrapper.findAll('.trip-log-item__favourite')).toHaveLength(1)

    const dialog = await openFilters(wrapper)
    const toggle = dialog
      .findAll('.settings-toggle')
      .find((row) => row.text().includes('Only the starred trip'))!
    await toggle.get('input[role="switch"]').setValue(true)

    expect(listedIds(wrapper)).toEqual(['Sat, 3 Oct'])
    expect(useUiSettingsStore(pinia).tripLogOnlyFavourites).toBe(true)
    expect(wrapper.get('.trip-log-totals').text()).toBe(totalsBefore)
  })

  it('says so when no trip in the period is starred while only starred ones are listed', async () => {
    useUiSettingsStore(pinia).tripLogOnlyFavourites = true
    const wrapper = await mountView()

    expect(wrapper.get('.empty-state').text()).toBe(en.tripLog.emptyFavourites)
  })

  it('leaves the hidden trip out of the totals', async () => {
    const wrapper = await mountView()

    expect(wrapper.find('.trip-log-totals').text()).toContain('All trips (2)')
    expect(wrapper.find('.trip-log-totals').text()).toContain('Unclassified (0)')
  })

  // The export lives in the settings; the places open from the header and from a trip's end.
  it('has no export button, but one for the places beside the filters', async () => {
    const wrapper = await mountView()

    const actions = wrapper.findAll('.view-header__actions button')
    expect(actions.map((b) => b.classes().includes('toolbar-panel__btn'))).toEqual([false, true])
    expect(button(wrapper, en.tripLog.places.title)).toHaveLength(1)
    // The same icon as the settings button: a house reads as your places, a pin as one more place.
    expect(
      button(wrapper, en.tripLog.places.title)[0]!
        .find('font-awesome-icon-stub')
        .attributes('icon'),
    ).toBe('house')
    expect(button(wrapper, 'Export')).toHaveLength(0)
  })

  it('opens the list of places from the header, with no place started', async () => {
    const wrapper = await mountView()
    const modal = wrapper.findComponent({ name: 'CommutePlacesModal' })
    expect(modal.props('open')).toBe(false)

    await button(wrapper, en.tripLog.places.title)[0]!.trigger('click')

    expect(modal.props('open')).toBe(true)
    expect(modal.props('pick')).toBeNull()
  })

  it('reloads the trips when a place changes, also from the settings', async () => {
    await mountView()
    const loads = vi.mocked(tripLogApi.log).mock.calls.length

    useCommutePlacesStore(pinia).revision++
    await flushPromises()

    expect(tripLogApi.log).toHaveBeenCalledTimes(loads + 1)
  })

  it('joins a trip with the next one once confirmed, and offers none for the newest', async () => {
    vi.mocked(tripLogApi.mergeWithNext).mockResolvedValue(logEntry({ id: 1, distanceKm: 80 }))
    const wrapper = await mountView()

    await pickTrip(wrapper, 0)
    expect(button(wrapper, 'Join with next trip')).toHaveLength(0)
    await pickTrip(wrapper, 1)
    await button(wrapper, 'Join with next trip')[0]!.trigger('click')
    expect(tripLogApi.mergeWithNext).not.toHaveBeenCalled()

    await button(wrapper, 'Join trips?')[0]!.trigger('click')
    await flushPromises()

    expect(tripLogApi.mergeWithNext).toHaveBeenCalledWith(car.vin, 1)
    expect(button(wrapper, 'Join trips?')).toHaveLength(0)
  })

  it('says what a join does at the first tap, and leaves the trips as they are when let go', async () => {
    const wrapper = await mountView()

    await pickTrip(wrapper, 1)
    await button(wrapper, 'Join with next trip')[0]!.trigger('click')
    expect(wrapper.get('.confirm-hint').text()).toBe(en.tripLog.joinNextHint)
    await button(wrapper, 'Join trips?')[0]!.trigger('blur')

    expect(tripLogApi.mergeWithNext).not.toHaveBeenCalled()
    expect(button(wrapper, 'Join trips?')).toHaveLength(0)
  })

  it('undoes a join once confirmed, listing both trips again', async () => {
    const restored = [
      { ...trips[2]!, isJoined: false },
      logEntry({ id: 4, startedAt: '2026-10-03T08:00:00Z' }),
    ]
    vi.mocked(tripLogApi.log).mockResolvedValue([trips[0]!, { ...trips[2]!, isJoined: true }])
    vi.mocked(tripLogApi.unjoin).mockResolvedValue(restored)
    const wrapper = await mountView()
    expect(wrapper.findAll('.trip-log-item')).toHaveLength(2)

    await pickTrip(wrapper, 0)
    await button(wrapper, 'Undo join')[0]!.trigger('click')
    expect(tripLogApi.unjoin).not.toHaveBeenCalled()

    // The log is loaded again after the undo, since the second trip may start in another month.
    vi.mocked(tripLogApi.log).mockResolvedValue([trips[0]!, ...restored])
    const loads = vi.mocked(tripLogApi.log).mock.calls.length
    await button(wrapper, 'Undo join?')[0]!.trigger('click')
    await flushPromises()

    expect(tripLogApi.unjoin).toHaveBeenCalledWith(car.vin, 3)
    expect(tripLogApi.log).toHaveBeenCalledTimes(loads + 1)
    expect(button(wrapper, 'Undo join?')).toHaveLength(0)
    expect(wrapper.findAll('.trip-log-item')).toHaveLength(3)
  })

  it('hides a trip, which then leaves the list', async () => {
    vi.mocked(tripLogApi.setHidden).mockResolvedValue({ ...trips[2]!, isHidden: true })
    const wrapper = await mountView()

    await pickTrip(wrapper, 0)
    await button(wrapper, 'Hide')[0]!.trigger('click')
    await flushPromises()

    expect(tripLogApi.setHidden).toHaveBeenCalledWith(car.vin, 3, true)
    expect(listedIds(wrapper)).toEqual(['Thu, 1 Oct'])
    await openFilters(wrapper)
    expect(hiddenLabel(wrapper)).toBe('Show 2 hidden trips')
  })

  it('puts the period and the hidden trips behind the filters button, and names the period', async () => {
    const wrapper = await mountView()

    expect(wrapper.find('select').exists()).toBe(false)
    expect(wrapper.get('.view-header__caption').text()).toBe('October 2026')
    const dialog = await openFilters(wrapper)
    expect(dialog.findAll('select')).toHaveLength(2)
    expect(hiddenLabel(wrapper)).toBe('Show hidden trip')
  })

  it('loads the whole year when the month is cleared', async () => {
    const wrapper = await mountView()

    // The first option, "Whole year", has no month.
    const dialog = await openFilters(wrapper)
    const month = dialog.findAll('select')[1]!
    ;(month.element as HTMLSelectElement).selectedIndex = 0
    await month.trigger('change')
    await flushPromises()

    const [, from, to] = vi.mocked(tripLogApi.log).mock.lastCall!
    expect(new Date(from).getMonth()).toBe(0)
    expect(new Date(to).getFullYear()).toBe(2027)
    expect(wrapper.get('.view-header__caption').text()).toBe('2026')
  })

  it('comes back on the period and the hidden trips it was left on', async () => {
    const first = await mountView()
    const dialog = await openFilters(first)
    const month = dialog.findAll('select')[1]!
    ;(month.element as HTMLSelectElement).selectedIndex = 0
    await month.trigger('change')
    await dialog.get('input[role="switch"]').setValue(true)
    await flushPromises()
    first.unmount()

    const wrapper = await mountView()

    expect(wrapper.get('.view-header__caption').text()).toBe('2026')
    const [, from] = vi.mocked(tripLogApi.log).mock.lastCall!
    expect(new Date(from).getMonth()).toBe(0)
    expect(listedIds(wrapper)).toEqual(['Sat, 3 Oct', 'Fri, 2 Oct', 'Thu, 1 Oct'])
    expect(useUiSettingsStore(pinia).tripLogPeriod).toEqual({ year: 2026, month: null })
  })

  it('keeps no period for the current month, so it follows the calendar', async () => {
    const wrapper = await mountView()
    const dialog = await openFilters(wrapper)
    const month = dialog.findAll('select')[1]!
    ;(month.element as HTMLSelectElement).selectedIndex = 0
    await month.trigger('change')
    await month.setValue('9')
    await flushPromises()

    expect(wrapper.get('.view-header__caption').text()).toBe('October 2026')
    expect(useUiSettingsStore(pinia).tripLogPeriod).toBeNull()
  })

  it('asks for no addresses while place names are switched off', async () => {
    pinia = createPinia()
    setActivePinia(pinia)
    useUiSettingsStore(pinia).placeNamesEnabled = false

    const wrapper = await mountView()

    expect(tripLogApi.resolvePlaces).not.toHaveBeenCalled()
    expect(wrapper.text()).toContain(en.tripLog.placesOff)
  })

  it('totals all trips and each purpose with its share of the distance', async () => {
    const wrapper = await mountView()
    const totals = wrapper.find('.trip-log-totals').text()

    expect(totals).toContain('All trips (2)')
    expect(totals).toContain('85.0km')
    expect(totals).toContain('Business (1)')
    expect(totals).toContain('50% of the distance')
    expect(wrapper.findAll('.trip-log-totals progress')).toHaveLength(4)
  })

  it('sums up the driving in a dialog behind the all trips card, not on the page', async () => {
    vi.mocked(tripLogApi.log).mockResolvedValue([
      logEntry({ id: 1, startedAt: '2026-10-01T07:00:00Z', endedAt: '2026-10-01T07:34:00Z' }),
      logEntry({ id: 3, startedAt: '2026-10-03T07:00:00Z', endedAt: '2026-10-03T07:34:00Z' }),
    ])
    const wrapper = await mountView()
    expect(wrapper.find('.trip-log-summary').exists()).toBe(false)

    await wrapper.get('.trip-log-totals__all .status-card').trigger('click')
    const dialog = wrapper.get('[role="dialog"]')
    expect(dialog.get('.detail-modal__title').text()).toBe(en.tripLog.summary.label)
    const summary = dialog.get('.trip-log-summary').text()

    // Two trips of 34 minutes and 42.5 km each.
    expect(summary).toContain('1h 8m')
    expect(summary).toContain('42.5km')
    expect(summary).toContain('75km/h')

    await dialog.get('.dialog-close').trigger('click')
    expect(wrapper.find('.trip-log-summary').exists()).toBe(false)
  })

  it('explains every total behind its info button', async () => {
    const wrapper = await mountView()

    // All trips, the phone's sum of the purposes and the four purposes; the driving figures
    // explain themselves in their dialog.
    expect(wrapper.findAll('.trip-log-totals .card-info-btn')).toHaveLength(6)

    await wrapper.find('.trip-log-totals__all .card-info-btn').trigger('click')
    const dialog = wrapper.find('[role="dialog"]')
    expect(dialog.find('.detail-modal__title').text()).toBe(en.tripLog.allTripsTitle)
    expect(dialog.text()).toContain(en.tripLog.cardDesc.allTrips)
  })

  it('marks every unclassified trip at once from a dialog behind the unclassified card', async () => {
    vi.mocked(tripLogApi.log).mockResolvedValue([logEntry({ id: 1 }), logEntry({ id: 2 })])
    const wrapper = await mountView()
    const clickable = () => wrapper.findAll('.trip-log-totals .status-card--clickable')

    // All trips, the phone's sum of the purposes and the unclassified card; no row of buttons.
    expect(clickable()).toHaveLength(3)
    expect(wrapper.find('.trip-log-classify').exists()).toBe(false)

    await clickable()[2]!.trigger('click')
    const dialog = wrapper.get('[role="dialog"]')
    expect(dialog.get('.detail-modal__title').text()).toBe(en.tripLog.classifyTitle)
    expect(dialog.text()).toContain('2 trips (85.0 km) have no purpose yet. Mark them all as:')

    await dialog.findAll('.trip-log-classify button')[1]!.trigger('click')
    await flushPromises()

    expect(tripLogApi.setPurpose).toHaveBeenCalledWith(car.vin, [1, 2], 'commute')
    expect(wrapper.find('.trip-log-classify').exists()).toBe(false)
    expect(wrapper.find('.trip-log-totals').text()).toContain('Unclassified (0)')
    expect(clickable()).toHaveLength(2)
  })

  it('opens the marking dialog in place of the purposes dialog on a phone', async () => {
    vi.mocked(tripLogApi.log).mockResolvedValue([logEntry({ id: 1 })])
    const wrapper = await mountView()

    await wrapper.get('.trip-log-totals__purposes .status-card').trigger('click')
    await wrapper.get('[role="dialog"] .status-card--clickable').trigger('click')

    const dialogs = wrapper.findAll('[role="dialog"]')
    expect(dialogs).toHaveLength(1)
    expect(dialogs[0]!.get('.detail-modal__title').text()).toBe(en.tripLog.classifyTitle)
  })

  it('shows no detail on a narrow screen until a trip is picked, then in a dialog', async () => {
    const wrapper = await mountView()

    expect(wrapper.find('.trip-log-detail').exists()).toBe(false)
    await pickTrip(wrapper, 1)

    expect(wrapper.find('.detail-modal .trip-log-detail').exists()).toBe(true)
    expect(tripLogApi.editor).toHaveBeenCalledWith(car.vin, 1)
    expect(wrapper.find('.detail-modal__footer .trip-log-actions').exists()).toBe(true)
    expect(wrapper.findAll('.trip-log-item')[1]!.classes()).toContain('list-row--selected')
  })

  it('opens on the trip another page asked for, once', async () => {
    const store = useTripLogStore(pinia)
    store.tripToShow = 1

    const wrapper = await mountView()

    expect(wrapper.find('.detail-modal .trip-log-detail').exists()).toBe(true)
    expect(tripLogApi.editor).toHaveBeenLastCalledWith(car.vin, 1)
    expect(store.tripToShow).toBeNull()
  })

  it('shows the newest trip beside the list on a wide screen, until another is picked', async () => {
    wideWindow()
    const wrapper = await mountView()
    const detail = () => wrapper.find('.list-detail__panel .trip-log-detail')

    expect(detail().exists()).toBe(true)
    expect(wrapper.find('.detail-modal .trip-log-detail').exists()).toBe(false)
    expect(tripLogApi.editor).toHaveBeenLastCalledWith(car.vin, 3)

    await pickTrip(wrapper, 1)

    expect(tripLogApi.editor).toHaveBeenLastCalledWith(car.vin, 1)
    expect(wrapper.findAll('.trip-log-item')[1]!.classes()).toContain('list-row--selected')
  })

  it("saves a trip's two ends as a route, after which the trip links to it", async () => {
    wideWindow()
    const newest = trips[2]!
    vi.mocked(favouriteRoutesApi.create).mockImplementation(async (_vin, input) =>
      favouriteRoute({ ...input, id: 7 }),
    )
    const wrapper = await mountView()

    await wrapper
      .findAll('.list-detail__panel button')
      .find((b) => b.text() === en.routes.save)!
      .trigger('click')
    await wrapper.get('#favourite-route-name').setValue('Weekly shop')
    await wrapper
      .findAll('[role="dialog"] button')
      .find((b) => b.text() === en.routes.form.save)!
      .trigger('click')
    await flushPromises()

    expect(favouriteRoutesApi.create).toHaveBeenCalledWith(car.vin, {
      name: 'Weekly shop',
      startLatitude: newest.startLatitude,
      startLongitude: newest.startLongitude,
      endLatitude: newest.endLatitude,
      endLongitude: newest.endLongitude,
      radiusMeters: 250,
      bothWays: true,
      notify: false,
    })
    expect(wrapper.find('.list-detail__panel .trip-log-actions__route').exists()).toBe(true)
    expect(
      wrapper.findAll('.list-detail__panel button').some((b) => b.text() === en.routes.save),
    ).toBe(false)
  })

  // Zwolle to Deventer, as the newest and oldest listed trips run; a third goes to Utrecht.
  const deventerRoute = favouriteRoute({
    id: 4,
    name: 'Office in Deventer',
    startLatitude: 52.5123,
    startLongitude: 6.0921,
    endLatitude: 52.2554,
    endLongitude: 6.1639,
  })
  const withUtrecht: TripLogEntry[] = [
    ...trips,
    logEntry({ id: 9, startedAt: '2026-10-04T07:00:00Z', endLatitude: 52.09, endLongitude: 5.12 }),
  ]

  it("lists one route's runs, with its usual time above the totals and its figures behind that", async () => {
    vi.mocked(tripLogApi.log).mockResolvedValue(withUtrecht)
    vi.mocked(favouriteRoutesApi.list).mockResolvedValue([deventerRoute])
    vi.mocked(favouriteRoutesApi.runs).mockResolvedValue({
      route: deventerRoute,
      runs: [trips[0]!],
    })
    useUiSettingsStore(pinia).tripLogRouteId = 4
    const wrapper = await mountView()

    expect(listedIds(wrapper)).toEqual(['Sat, 3 Oct', 'Thu, 1 Oct'])
    const card = wrapper.get('.trip-log-route .status-card')
    expect(card.get('.status-card__label').text()).toBe('Office in Deventer')
    expect(card.get('.status-card__value').text()).toBe('29 min')

    await card.trigger('click')
    await flushPromises()

    expect(favouriteRoutesApi.runs).toHaveBeenCalledWith(car.vin, 4)
    expect(wrapper.get('[role="dialog"] .list-detail-item__title').text()).toBe(
      'Office in Deventer',
    )

    await wrapper.get('.detail-modal__footer .btn').trigger('click')
    expect(wrapper.get('#favourite-route-name').element).toHaveProperty(
      'value',
      'Office in Deventer',
    )
  })

  it('asks for the runs again each time, showing the ones it knows meanwhile', async () => {
    vi.mocked(favouriteRoutesApi.list).mockResolvedValue([deventerRoute])
    vi.mocked(favouriteRoutesApi.runs).mockResolvedValueOnce({
      route: deventerRoute,
      runs: [trips[0]!],
    })
    useUiSettingsStore(pinia).tripLogRouteId = 4
    const wrapper = await mountView()
    const open = async () => {
      await wrapper.get('.trip-log-route .status-card').trigger('click')
      await flushPromises()
      return wrapper.findComponent({ name: 'FavouriteRouteSummary' }).props('runs') as unknown[]
    }
    expect(await open()).toHaveLength(1)
    await wrapper.get('[role="dialog"] .dialog-close').trigger('click')

    // Driven again since.
    let answer: (runs: FavouriteRouteRuns) => void = () => {}
    vi.mocked(favouriteRoutesApi.runs).mockReturnValueOnce(
      new Promise((resolve) => (answer = resolve)),
    )
    expect(await open()).toHaveLength(1)
    answer({ route: deventerRoute, runs: [trips[0]!, trips[2]!] })
    await flushPromises()

    expect(wrapper.findComponent({ name: 'FavouriteRouteSummary' }).props('runs')).toHaveLength(2)
  })

  it('says so when no trip in the period runs the chosen route', async () => {
    vi.mocked(favouriteRoutesApi.list).mockResolvedValue([
      { ...deventerRoute, endLatitude: 51.0, endLongitude: 4.0 },
    ])
    useUiSettingsStore(pinia).tripLogRouteId = 4
    const wrapper = await mountView()

    expect(wrapper.get('.empty-state').text()).toBe(en.routes.filter.empty)
  })

  it('finds trips by their route, notes or places, and says so when none match', async () => {
    vi.mocked(tripLogApi.log).mockResolvedValue(withUtrecht)
    vi.mocked(favouriteRoutesApi.list).mockResolvedValue([deventerRoute])
    const wrapper = await mountView()
    const search = wrapper.get('.trip-log-search input')

    await search.setValue('office deventer')
    expect(listedIds(wrapper)).toEqual(['Sat, 3 Oct', 'Thu, 1 Oct'])

    await search.setValue('nowhere')
    expect(wrapper.get('.empty-state').text()).toBe(en.tripLog.search.empty)

    await search.setValue('')
    expect(listedIds(wrapper)).toHaveLength(3)
  })

  it('changes the route a trip runs from its chip, and lists every trip once that route goes', async () => {
    wideWindow()
    vi.mocked(favouriteRoutesApi.list).mockResolvedValue([deventerRoute])
    vi.mocked(favouriteRoutesApi.remove).mockResolvedValue(undefined)
    const settings = useUiSettingsStore(pinia)
    settings.tripLogRouteId = 4
    const wrapper = await mountView()

    await wrapper.get('.list-detail__panel .trip-log-actions__route').trigger('click')
    expect((wrapper.get('#favourite-route-name').element as HTMLInputElement).value).toBe(
      'Office in Deventer',
    )
    const remove = () =>
      wrapper.findAll('[role="dialog"] button').find((b) => b.text().startsWith('Remove'))!
    await remove().trigger('click')
    await remove().trigger('click')
    await flushPromises()

    expect(favouriteRoutesApi.remove).toHaveBeenCalledWith(car.vin, 4)
    expect(settings.tripLogRouteId).toBeNull()
    expect(wrapper.find('.trip-log-route').exists()).toBe(false)
  })
})
