import { describe, it, expect, beforeEach, vi, afterEach } from 'vitest'
import { mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import { createPinia, setActivePinia } from 'pinia'
import TripLogDetail from '../TripLogDetail.vue'
import en from '@/locales/en.json'
import type { TripLogEntry } from '@/services/tripLogApi'
import type { TripPoint, Vehicle } from '@/services/vehicleApi'
import { deventer, logEntry, zwolle } from '@/services/__tests__/tripLogFixtures'
import type { CommutePlace } from '@/services/commutePlacesApi'
import { resetConnection } from '@/composables/useConnection'
import { setBrowserOnline } from '@/composables/__tests__/connectionStub'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { useVehicleStore } from '@/stores/vehicle'

// The map and the chart draw on canvases and tiles jsdom has none of; their own specs cover them.
vi.mock('../TripRouteMap.vue', () => ({
  default: {
    name: 'TripRouteMap',
    props: ['points', 'loading', 'tripId', 'linkToMap'],
    template: '<div class="route-map" />',
  },
}))
const downloadGpx = vi.hoisted(() => vi.fn<(filename: string, gpx: string) => void>())
vi.mock('@/utils/download', () => ({ downloadGpx }))
vi.mock('../StatsChartCard.vue', () => ({
  default: {
    name: 'StatsChartCard',
    props: ['title', 'data'],
    template: '<div class="speed-chart" />',
  },
}))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

beforeEach(() => {
  localStorage.clear()
  setActivePinia(createPinia())
})

const car: Vehicle = {
  id: 1,
  vin: 'FAKEVN00000000001',
  name: null,
  model: 'Test car',
  series: null,
  createdAt: '2026-01-01T00:00:00Z',
  vehicleType: 'bev',
  vehicleTypeOverride: null,
  hvBatteryCapacityKwh: null,
  supportsTargetSoc: false,
  hasPowerTailgate: false,
  seatHeatingMaxLevel: 3,
  hasSteeringWheelHeating: true,
  hasSunroof: false,
  canHeatBatteryNow: true,
}

const fix = (speed: number | null): TripPoint => ({
  recordedAt: '2026-09-24T12:40:00.000Z',
  latitude: 52.4,
  longitude: 6.1,
  speed,
})

function mountDetail(
  entry: TripLogEntry,
  props: Partial<{
    routePoints: TripPoint[] | null
    routeError: string | null
    placesShown: boolean
    saving: boolean
    commutePlaces: CommutePlace[]
    canJoinNext: boolean
    favouriteRoute: { id: number; name: string } | null
    elevation: { recordedAt: string; elevationM: number }[]
    drivers: { id: number; name: string; trackerIds: string[] }[]
  }> = {},
) {
  return mount(TripLogDetail, {
    props: {
      entry,
      routePoints: null,
      routeLoading: false,
      routeError: null,
      placesShown: true,
      placesResolving: false,
      saving: false,
      commutePlaces: [],
      canJoinNext: true,
      ...props,
    },
    global: {
      plugins: [i18n],
      stubs: {
        FontAwesomeIcon: true,
        RouterLink: {
          props: ['to'],
          template: '<a class="router-link" :data-to="JSON.stringify(to)"><slot /></a>',
        },
      },
    },
  })
}

type Wrapper = ReturnType<typeof mountDetail>

function purposeButton(wrapper: Wrapper, label: string) {
  return wrapper.findAll('.trip-log-purpose').find((b) => b.text() === label)!
}

function button(wrapper: Wrapper, text: string) {
  return wrapper.findAll('button').find((b) => b.text() === text)
}

function labels(wrapper: Wrapper) {
  return wrapper.findAll('.detail-figure dt').map((dt) => dt.text())
}

function figure(wrapper: Wrapper, label: string) {
  return wrapper
    .findAll('.detail-figure')
    .find((f) => f.find('dt').text() === label)!
    .find('dd')
    .text()
    .replace(/\s+/g, '')
}

describe('TripLogDetail', () => {
  it('shows the distance, duration and speeds of the trip', () => {
    const wrapper = mountDetail(logEntry())

    expect(figure(wrapper, 'Distance')).toBe('42.5km')
    expect(figure(wrapper, 'Duration')).toBe('34min')
    expect(figure(wrapper, 'Avg speed')).toBe('72km/h')
    expect(figure(wrapper, 'Top speed')).toBe('104km/h')
  })

  it('shows the odometer at either end under the distance', () => {
    expect(mountDetail(logEntry()).find('.detail-figure__note').text()).toBe('24,010.0 - 24,052.5')
    expect(
      mountDetail(logEntry({ odometerEndKm: null }))
        .find('.detail-figure__note')
        .exists(),
    ).toBe(false)
  })

  it('shows the battery energy the trip used, with the charge level at either end', () => {
    useUiSettingsStore().vehicleTypeOverride = 'bev'
    const wrapper = mountDetail(logEntry())

    expect(figure(wrapper, 'Consumed')).toBe('6.4kWh')
    const notes = wrapper.findAll('.detail-figure__note')
    const note = notes[notes.length - 1]!
    expect(note.text()).toBe('60% → 50% · 10% used')
    expect(note.attributes('title')).toBe('Charge level')
  })

  it('says the battery gained energy, not a negative use, when it ends fuller', () => {
    useUiSettingsStore().vehicleTypeOverride = 'bev'
    const wrapper = mountDetail(
      logEntry({
        batteryStartSocPercent: 50,
        batteryEndSocPercent: 52,
        batteryStartHvSocKwh: 32,
        batteryEndHvSocKwh: 33.3,
      }),
    )

    expect(labels(wrapper)).not.toContain('Consumed')
    expect(figure(wrapper, 'Gained')).toBe('1.3kWh')
    const notes = wrapper.findAll('.detail-figure__note')
    expect(notes[notes.length - 1]!.text()).toBe('50% → 52% · 2% gained')
  })

  it('scales the energy to the capacity set for a plug-in hybrid', () => {
    useVehicleStore().vehicles = [{ ...car, vehicleType: 'phev', hvBatteryCapacityKwh: 23 }]

    expect(figure(mountDetail(logEntry()), 'Consumed')).toBe('2.3kWh')
  })

  it('shows no battery energy on a plain hybrid', () => {
    useUiSettingsStore().vehicleTypeOverride = 'hev'

    expect(labels(mountDetail(logEntry()))).not.toContain('Consumed')
  })

  it('shows no battery energy when the trip has no readings at either end', () => {
    useUiSettingsStore().vehicleTypeOverride = 'bev'
    const wrapper = mountDetail(
      logEntry({
        batteryStartSocPercent: null,
        batteryEndSocPercent: null,
        batteryStartHvSocKwh: null,
        batteryEndHvSocKwh: null,
        batteryStartHvTotalCapacityKwh: null,
        batteryEndHvTotalCapacityKwh: null,
      }),
    )

    expect(labels(wrapper)).not.toContain('Consumed')
  })

  it('names the purpose under the date', () => {
    const badge = mountDetail(logEntry({ purpose: 'private' })).find('.trip-log-detail__badge')

    expect(badge.text()).toBe('Private')
    expect(badge.classes()).toContain('badge-success')
  })

  it('shows the fuel a hybrid burned on the trip, and its consumption', () => {
    useUiSettingsStore().vehicleTypeOverride = 'hev'
    const wrapper = mountDetail(logEntry({ counterUsed: 255 }))

    expect(figure(wrapper, 'Fuel used')).toBe('2.55L')
    expect(figure(wrapper, 'Consumption')).toBe('6.0L/100km')
  })

  it('shows no fuel on a car whose counter holds energy', () => {
    useUiSettingsStore().vehicleTypeOverride = 'bev'
    const wrapper = mountDetail(logEntry({ counterUsed: 255 }))

    expect(labels(wrapper)).not.toContain('Fuel used')
    expect(labels(wrapper)).not.toContain('Consumption')
  })

  it('saves the route it shows as a GPX file, named after the trip', async () => {
    const wrapper = mountDetail(logEntry({ startPlace: null, endPlace: null }), {
      placesShown: false,
      routePoints: [fix(50), fix(80)],
    })

    await button(wrapper, en.tripLog.gpx.download)!.trigger('click')

    expect(downloadGpx).toHaveBeenCalledOnce()
    const [filename, gpx] = downloadGpx.mock.calls[0]!
    expect(filename).toMatch(/^trip-2026-09-24-\d{4}\.gpx$/)
    expect(gpx.match(/<trkpt /g)).toHaveLength(2)
    expect(gpx).toContain('52.51230, 6.09210 to 52.25540, 6.16390')
  })

  it('offers no GPX file without a route to put in it', () => {
    expect(button(mountDetail(logEntry()), en.tripLog.gpx.download)).toBeUndefined()
  })

  it('draws the elevation profile once there are heights to draw', () => {
    expect(mountDetail(logEntry()).findAll('.speed-chart')).toHaveLength(0)

    const charts = mountDetail(logEntry(), {
      elevation: [
        { recordedAt: '2026-09-24T12:32:00.000Z', elevationM: 2 },
        { recordedAt: '2026-09-24T12:50:00.000Z', elevationM: 9 },
      ],
    }).findAllComponents({ name: 'StatsChartCard' })

    expect(charts.map((c) => c.props('title'))).toEqual([en.tripLog.detail.elevationChart])
  })

  it('shows a dash for speeds the car did not report', () => {
    const wrapper = mountDetail(logEntry({ maxSpeedKmh: null, avgMovingSpeedKmh: null }))

    expect(figure(wrapper, 'Top speed')).toBe('-')
  })

  it('draws the speed chart only when a fix carried a speed', () => {
    expect(
      mountDetail(logEntry(), { routePoints: [fix(null), fix(null)] })
        .find('.speed-chart')
        .exists(),
    ).toBe(false)
    expect(
      mountDetail(logEntry(), { routePoints: [fix(30), fix(50)] })
        .find('.speed-chart')
        .exists(),
    ).toBe(true)
  })

  it('says when the route could not be loaded', () => {
    const wrapper = mountDetail(logEntry(), { routeError: 'Offline' })

    expect(wrapper.text()).toContain(en.tripLog.detail.routeUnavailable)
  })

  it('offers each end of the trip to set as home or work', async () => {
    const wrapper = mountDetail(logEntry({ startPlace: zwolle, endPlace: deventer }))
    const ends = wrapper.findAll('.trip-log-detail__place')

    expect(ends.map((e) => e.text())).toEqual([
      'Grote Markt 1, 8011 PK Zwolle',
      'Brink 2, 7411 BT Deventer',
    ])
    await ends[1]!.trigger('click')

    expect(wrapper.emitted('pickPlace')).toEqual([[52.2554, 6.1639]])
  })

  it('marks the purpose the trip has', () => {
    const wrapper = mountDetail(logEntry({ purpose: 'commute' }))

    expect(purposeButton(wrapper, 'Commute').attributes('aria-pressed')).toBe('true')
    expect(purposeButton(wrapper, 'Business').attributes('aria-pressed')).toBe('false')
  })

  it('saves a purpose with the notes the trip already has', async () => {
    const wrapper = mountDetail(logEntry({ notes: 'Client visit' }))

    await purposeButton(wrapper, 'Business').trigger('click')

    expect(wrapper.emitted('save')).toEqual([['business', 'Client visit']])
  })

  it('clears the purpose when the one it has is chosen again', async () => {
    const wrapper = mountDetail(logEntry({ purpose: 'private' }))

    await purposeButton(wrapper, 'Private').trigger('click')

    expect(wrapper.emitted('save')).toEqual([[null, null]])
  })

  describe('who drove', () => {
    const drivers = [
      { id: 1, name: 'Sam', trackerIds: [] },
      { id: 2, name: 'Robin', trackerIds: [] },
    ]
    const driverChip = (wrapper: ReturnType<typeof mountDetail>, name: string) =>
      wrapper
        .find('.trip-log-detail__driver')
        .findAll('button')
        .find((b) => b.text() === name)!

    it('is not offered while the car has no drivers', () => {
      expect(mountDetail(logEntry()).find('.trip-log-detail__driver').exists()).toBe(false)
    })

    it('marks the driver the phones said, and saves another one chosen', async () => {
      const wrapper = mountDetail(
        logEntry({ driverId: 1, driverIsAutomatic: true, onBoardDriverIds: [1] }),
        { drivers },
      )

      expect(driverChip(wrapper, 'Sam').attributes('aria-pressed')).toBe('true')
      expect(wrapper.text()).toContain(en.tripLog.driver.automaticHint)
      await driverChip(wrapper, 'Robin').trigger('click')

      expect(wrapper.emitted('setDriver')).toEqual([[2]])
    })

    it('asks who drove when two drivers were on board, and hands a choice back to the phones', async () => {
      const asks = mountDetail(logEntry({ driverId: null, onBoardDriverIds: [1, 2] }), { drivers })
      const chosen = mountDetail(logEntry({ driverId: 2, onBoardDriverIds: [1, 2] }), { drivers })

      expect(asks.find('.trip-log-detail__ask-driver').text()).toBe(en.tripLog.driver.ask)
      await driverChip(chosen, 'Robin').trigger('click')

      expect(chosen.find('.trip-log-detail__ask-driver').exists()).toBe(false)
      expect(chosen.emitted('setDriver')).toEqual([[null]])
    })
  })

  it('saves trimmed notes once the field changes, and a blank field as no notes', async () => {
    const wrapper = mountDetail(logEntry({ purpose: 'business', notes: 'Old' }))
    const notes = wrapper.find('input.trip-log-detail__notes')

    await notes.setValue('  New notes ')
    await notes.setValue('   ')

    expect(wrapper.emitted('save')).toEqual([
      ['business', 'New notes'],
      ['business', null],
    ])
  })

  it('does not save notes that did not change', async () => {
    const wrapper = mountDetail(logEntry({ notes: 'Same' }))

    await wrapper.find('input.trip-log-detail__notes').setValue('Same ')

    expect(wrapper.emitted('save')).toBeUndefined()
  })

  it('shows the next trip notes when another trip is picked', async () => {
    const wrapper = mountDetail(logEntry({ id: 1, notes: 'First' }))

    await wrapper.setProps({ entry: logEntry({ id: 2, notes: null }) })

    expect((wrapper.find('input.trip-log-detail__notes').element as HTMLInputElement).value).toBe(
      '',
    )
  })

  it('holds its controls while a change is being saved', () => {
    const wrapper = mountDetail(logEntry(), { saving: true })

    expect(
      wrapper.findAll('.trip-log-purpose').every((b) => b.attributes('disabled') !== undefined),
    ).toBe(true)
    expect(wrapper.find('input.trip-log-detail__notes').attributes('disabled')).toBeDefined()
  })

  it('hides a trip, and shows a hidden one again', async () => {
    const shown = mountDetail(logEntry())
    const hidden = mountDetail(logEntry({ isHidden: true }))

    await button(shown, 'Hide')!.trigger('click')
    await button(hidden, 'Show again')!.trigger('click')

    expect(shown.emitted('setHidden')).toEqual([[true]])
    expect(hidden.emitted('setHidden')).toEqual([[false]])
  })

  it('offers to save the trip as a route, or to change the route it is a run of', async () => {
    const plain = mountDetail(logEntry())
    const run = mountDetail(logEntry(), { favouriteRoute: { id: 4, name: 'Home to Utrecht' } })

    await button(plain, 'Save as route')!.trigger('click')
    await button(run, 'Route: Home to Utrecht')!.trigger('click')

    expect(plain.emitted('saveRoute')).toHaveLength(1)
    expect(button(run, 'Save as route')).toBeUndefined()
    expect(run.emitted('editRoute')).toEqual([[4]])
  })

  it('stars a trip, and takes the star off a starred one', async () => {
    const plain = mountDetail(logEntry())
    const starred = mountDetail(logEntry({ isFavourite: true }))

    await button(plain, 'Star')!.trigger('click')
    await button(starred, 'Remove star')!.trigger('click')

    expect(plain.emitted('setFavourite')).toEqual([[true]])
    expect(starred.emitted('setFavourite')).toEqual([[false]])
    expect(button(starred, 'Remove star')!.attributes('aria-pressed')).toBe('true')
    expect(button(starred, 'Remove star')!.classes()).toContain('trip-log-detail__star--on')
  })

  it('leaves the link to the map to the route preview, which offers none for a hidden trip', () => {
    const routeMap = (e: TripLogEntry) => mountDetail(e).findComponent({ name: 'TripRouteMap' })
    const mapLinks = mountDetail(logEntry())
      .findAll('.router-link')
      .filter((l) => JSON.parse(l.attributes('data-to')!).name === 'map')

    expect(mapLinks).toHaveLength(0)
    expect(routeMap(logEntry()).props('linkToMap')).toBe(true)
    expect(routeMap(logEntry({ isHidden: true })).props('linkToMap')).toBe(false)
  })

  it('leaves the route editor to the route preview, handing it the trip', () => {
    const wrapper = mountDetail(logEntry({ id: 9 }))

    expect(wrapper.findAll('.router-link')).toHaveLength(0)
    expect(button(wrapper, 'Edit route')).toBeUndefined()
    expect(wrapper.findComponent({ name: 'TripRouteMap' }).props('tripId')).toBe(9)
  })

  it('asks to join with the next trip at a second tap, but not for the newest', async () => {
    const wrapper = mountDetail(logEntry())

    await button(wrapper, 'Join with next trip')!.trigger('click')
    expect(wrapper.emitted('joinNext')).toBeUndefined()
    await button(wrapper, 'Join trips?')!.trigger('click')

    expect(wrapper.emitted('joinNext')).toHaveLength(1)
    expect(
      button(mountDetail(logEntry(), { canJoinNext: false }), 'Join with next trip'),
    ).toBeUndefined()
  })

  it('asks to undo a join at a second tap, only on a trip that was joined', async () => {
    const wrapper = mountDetail(logEntry({ isJoined: true }))

    await button(wrapper, 'Undo join')!.trigger('click')
    expect(wrapper.emitted('unjoin')).toBeUndefined()
    await button(wrapper, 'Undo join?')!.trigger('click')

    expect(wrapper.emitted('unjoin')).toHaveLength(1)
    expect(button(mountDetail(logEntry()), 'Undo join')).toBeUndefined()
  })

  it('says when a commute was marked automatically', () => {
    const automatic = mountDetail(logEntry({ purpose: 'commute', purposeIsAutomatic: true }))
    const chosen = mountDetail(logEntry({ purpose: 'commute' }))

    expect(automatic.find('.list-detail-item__mark').text()).toBe(en.tripLog.places.automaticHint)
    expect(chosen.find('.list-detail-item__mark').exists()).toBe(false)
  })

  it('marks a trip whose route was edited', () => {
    expect(
      mountDetail(logEntry({ isEdited: true }))
        .find('.trip-log-detail__edited')
        .text(),
    ).toBe(en.tripLog.editedHint)
  })

  it('says when no poll caught the trip, and nothing for one the car reported', () => {
    expect(
      mountDetail(logEntry({ isUnseen: true }))
        .find('.trip-log-detail__unseen')
        .text(),
    ).toBe(en.tripLog.unseenHint)
    expect(mountDetail(logEntry()).find('.trip-log-detail__unseen').exists()).toBe(false)
  })
})

describe('TripLogDetail without the server', () => {
  beforeEach(() => setBrowserOnline(false))
  afterEach(() => {
    vi.restoreAllMocks()
    resetConnection()
  })

  it('shows the purpose and notes but lets neither change, and offers no actions', () => {
    const wrapper = mountDetail(logEntry({ purpose: 'business', notes: 'Client visit' }))

    expect(purposeButton(wrapper, 'Business').attributes('disabled')).toBeDefined()
    expect((wrapper.find('input').element as HTMLInputElement).value).toBe('Client visit')
    expect(wrapper.find('input').attributes('disabled')).toBeDefined()
    expect(wrapper.find('.trip-log-detail__actions').exists()).toBe(false)
    expect(wrapper.find('.trip-log-detail__place').attributes('disabled')).toBeDefined()
  })
})
