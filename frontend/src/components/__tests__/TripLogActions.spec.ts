import { describe, it, expect, beforeEach, vi, afterEach } from 'vitest'
import { mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import TripLogActions from '../TripLogActions.vue'
import en from '@/locales/en'
import type { TripLogEntry } from '@/services/tripLogApi'
import type { TripPoint } from '@/services/vehicleApi'
import { logEntry } from '@/services/__tests__/tripLogFixtures'
import { resetConnection } from '@/composables/useConnection'
import { setBrowserOnline } from '@/composables/__tests__/connectionStub'
import { PHONE_MEDIA_QUERY } from '@/utils/viewport'

const downloadGpx = vi.hoisted(() => vi.fn<(filename: string, gpx: string) => void>())
vi.mock('@/utils/download', () => ({ downloadGpx }))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

const fix = (speed: number | null): TripPoint => ({
  recordedAt: '2026-09-24T12:40:00.000Z',
  latitude: 52.4,
  longitude: 6.1,
  speed,
})

function mountActions(
  entry: TripLogEntry,
  props: Partial<{
    routePoints: TripPoint[] | null
    placesShown: boolean
    saving: boolean
    canJoinNext: boolean
    favouriteRoute: { id: number; name: string } | null
  }> = {},
) {
  return mount(TripLogActions, {
    props: {
      entry,
      routePoints: null,
      placesShown: true,
      placesResolving: false,
      saving: false,
      commutePlaces: [],
      canJoinNext: true,
      ...props,
    },
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
  })
}

type Wrapper = ReturnType<typeof mountActions>

function button(wrapper: Wrapper, text: string) {
  return wrapper.findAll('button').find((b) => b.text() === text)
}

beforeEach(() => downloadGpx.mockClear())

describe('TripLogActions', () => {
  it('saves the route it shows as a GPX file, named after the trip', async () => {
    const wrapper = mountActions(logEntry({ startPlace: null, endPlace: null }), {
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
    expect(button(mountActions(logEntry()), en.tripLog.gpx.download)).toBeUndefined()
  })

  it('hides a trip, and shows a hidden one again', async () => {
    const shown = mountActions(logEntry())
    const hidden = mountActions(logEntry({ isHidden: true }))

    await button(shown, 'Hide')!.trigger('click')
    await button(hidden, 'Show again')!.trigger('click')

    expect(shown.emitted('setHidden')).toEqual([[true]])
    expect(hidden.emitted('setHidden')).toEqual([[false]])
  })

  it('offers to save the trip as a route, or to change the route it is a run of', async () => {
    const plain = mountActions(logEntry())
    const run = mountActions(logEntry(), { favouriteRoute: { id: 4, name: 'Home to Utrecht' } })

    await button(plain, 'Save as route')!.trigger('click')
    await button(run, 'Route: Home to Utrecht')!.trigger('click')

    expect(plain.emitted('saveRoute')).toHaveLength(1)
    expect(button(run, 'Save as route')).toBeUndefined()
    expect(run.emitted('editRoute')).toEqual([[4]])
  })

  it('stars a trip, and takes the star off a starred one', async () => {
    const plain = mountActions(logEntry())
    const starred = mountActions(logEntry({ isFavourite: true }))

    await button(plain, 'Star')!.trigger('click')
    await button(starred, 'Remove star')!.trigger('click')

    expect(plain.emitted('setFavourite')).toEqual([[true]])
    expect(starred.emitted('setFavourite')).toEqual([[false]])
    expect(button(starred, 'Remove star')!.attributes('aria-pressed')).toBe('true')
    expect(button(starred, 'Remove star')!.classes()).toContain('trip-log-actions__star--on')
  })

  it('asks to join with the next trip at a second tap, but not for the newest', async () => {
    const wrapper = mountActions(logEntry())

    await button(wrapper, 'Join with next trip')!.trigger('click')
    expect(wrapper.emitted('joinNext')).toBeUndefined()
    await button(wrapper, 'Join trips?')!.trigger('click')

    expect(wrapper.emitted('joinNext')).toHaveLength(1)
    expect(
      button(mountActions(logEntry(), { canJoinNext: false }), 'Join with next trip'),
    ).toBeUndefined()
  })

  it('asks to undo a join at a second tap, only on a trip that was joined', async () => {
    const wrapper = mountActions(logEntry({ isJoined: true }))

    await button(wrapper, 'Undo join')!.trigger('click')
    expect(wrapper.emitted('unjoin')).toBeUndefined()
    await button(wrapper, 'Undo join?')!.trigger('click')

    expect(wrapper.emitted('unjoin')).toHaveLength(1)
    expect(button(mountActions(logEntry()), 'Undo join')).toBeUndefined()
  })

  it('holds its buttons while a change is being saved', () => {
    const wrapper = mountActions(logEntry(), { saving: true })

    expect(wrapper.findAll('button').every((b) => b.attributes('disabled') !== undefined)).toBe(
      true,
    )
  })
})

describe('TripLogActions on a phone', () => {
  beforeEach(() => {
    vi.stubGlobal('matchMedia', (query: string) => ({
      matches: query === PHONE_MEDIA_QUERY,
      media: query,
      addEventListener: () => {},
      removeEventListener: () => {},
    }))
  })
  afterEach(() => vi.unstubAllGlobals())

  const shown = (wrapper: Wrapper) =>
    wrapper.findAll('button').map((b) => [b.text(), b.attributes('aria-label')])

  it('shows the clear ones as icons and the rest by one word, each still named in full', () => {
    const wrapper = mountActions(logEntry(), { routePoints: [fix(50), fix(80)] })

    expect(shown(wrapper)).toEqual([
      ['', en.tripLog.star],
      ['', en.tripLog.gpx.download],
      ['', en.tripLog.hide],
      [en.routes.saveShort, en.routes.save],
      [en.tripLog.joinNextShort, en.tripLog.joinNext],
    ])
  })

  it('shows only the name of the route the trip is a run of', () => {
    const wrapper = mountActions(logEntry(), { favouriteRoute: { id: 4, name: 'Home to Utrecht' } })

    expect(shown(wrapper)).toContainEqual(['Home to Utrecht', 'Route: Home to Utrecht'])
  })

  it('still asks in words before joining', async () => {
    const wrapper = mountActions(logEntry())

    await button(wrapper, en.tripLog.joinNextShort)!.trigger('click')

    expect(button(wrapper, en.tripLog.joinNextConfirm)!.attributes('aria-label')).toContain(
      en.tripLog.joinNextConfirm,
    )
    expect(wrapper.text()).toContain(en.tripLog.joinNextHint)
  })
})

describe('TripLogActions without the server', () => {
  beforeEach(() => setBrowserOnline(false))
  afterEach(() => {
    vi.restoreAllMocks()
    resetConnection()
  })

  it('offers only the GPX file, and nothing without a route', () => {
    const withRoute = mountActions(logEntry(), { routePoints: [fix(50), fix(80)] })

    expect(withRoute.findAll('button').map((b) => b.text())).toEqual([en.tripLog.gpx.download])
    expect(mountActions(logEntry()).find('.trip-log-actions').exists()).toBe(false)
  })
})
