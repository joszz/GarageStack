import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { enableAutoUnmount, flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import { createMemoryHistory, createRouter } from 'vue-router'
import en from '@/locales/en.json'
import { ApiError } from '@/services/apiCore'
import { worldApi, type WorldAlbum } from '@/services/worldApi'
import type { Vehicle } from '@/services/vehicleApi'
import { feat, stamp, town, world } from '@/services/__tests__/worldFixtures'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { useVehicleStore } from '@/stores/vehicle'
import { PHONE_MEDIA_QUERY, WIDE_MEDIA_QUERY } from '@/utils/viewport'
import { shrinkPhoto } from '@/utils/photo'
import MyWorldView from '../MyWorldView.vue'

vi.mock('@/components/world/WorldMapCard.vue', () => ({
  default: { name: 'WorldMapCard', props: ['world'], template: '<div class="map-stub" />' },
}))
vi.mock('@/utils/photo', () => ({ shrinkPhoto: vi.fn<() => Promise<Blob | null>>() }))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
const VIN = 'FAKEVN00000000001'
const album = (over: Partial<WorldAlbum> = {}): WorldAlbum => ({
  stamps: [stamp()],
  styles: ['classic', 'coast', 'night'],
  ...over,
})
const nothingLeft = { available: true, found: 0, pending: false }

enableAutoUnmount(afterEach)

function setWide(wide: boolean) {
  vi.stubGlobal('matchMedia', (query: string) => ({
    matches: query === (wide ? WIDE_MEDIA_QUERY : PHONE_MEDIA_QUERY),
    addEventListener: () => undefined,
    removeEventListener: () => undefined,
  }))
}

async function mountView(path = '/my-world') {
  const empty = { component: { render: () => null } }
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/my-world', name: 'myWorld', ...empty },
      { path: '/map', name: 'map', ...empty },
      { path: '/trip-log', name: 'tripLog', ...empty },
    ],
  })
  await router.push(path)
  useVehicleStore().vehicles = [{ id: 1, vin: VIN } as Vehicle]
  const wrapper = mount(MyWorldView, {
    global: { plugins: [i18n, router], stubs: { FontAwesomeIcon: true, Teleport: true } },
  })
  await flushPromises()
  return { wrapper, router }
}

beforeEach(() => {
  setActivePinia(createPinia())
  setWide(true)
  vi.spyOn(worldApi, 'get').mockResolvedValue(world())
  vi.spyOn(worldApi, 'album').mockResolvedValue(album())
  vi.spyOn(worldApi, 'lookUp').mockResolvedValue(nothingLeft)
})
afterEach(() => {
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
  vi.useRealTimers()
})

describe('MyWorldView', () => {
  it('opens on the map with the badges earned, in the reader’s own unit', async () => {
    vi.mocked(worldApi.get).mockResolvedValue(
      world({
        feats: [
          feat({ kind: 'distance', value: 5000, unit: 'km' }),
          feat({ kind: 'distance', value: 1000, unit: 'mi' }),
          feat(),
        ],
      }),
    )
    useUiSettingsStore().units = { ...useUiSettingsStore().units, distance: 'km' }
    const { wrapper } = await mountView()

    expect(wrapper.find('.map-stub').exists()).toBe(true)
    expect(wrapper.findAll('.world-badges__name').map((n) => n.text())).toEqual([
      'Sea level',
      'Over the hills',
    ])
    expect(wrapper.findAll('.world-badge__label')[1]!.text()).toBe('5,000 KM')
  })

  it('shows the last few badges and the others as a pile, by what they are about', async () => {
    setWide(false)
    vi.mocked(worldApi.get).mockResolvedValue(
      world({
        feats: [
          feat({ kind: 'distance', value: 1000, unit: 'km', earnedOn: null }),
          feat({ kind: 'areas', value: 500, earnedOn: '2026-12-01' }),
          feat({ kind: 'longTrip', value: 100, unit: 'km', earnedOn: '2026-12-02' }),
          feat({ kind: 'highest', value: 1200, earnedOn: '2026-12-03' }),
          feat({ kind: 'region', earnedOn: '2026-12-04' }),
          feat({ kind: 'coast', earnedOn: '2026-12-05' }),
        ],
      }),
    )
    useUiSettingsStore().units = { ...useUiSettingsStore().units, distance: 'km' }
    const { wrapper } = await mountView()
    const names = () => wrapper.findAll('.world-badges__name').map((n) => n.text())
    const newest = ['Sea level', 'Another province', 'Top of the world', 'Roof box']
    expect(names()).toHaveLength(4)
    expect(names()[0]).toBe(newest[0])
    const pile = wrapper.find('.world-pile')
    expect(pile.text()).toContain('2 more badges')

    await pile.trigger('click')
    expect(names()).toHaveLength(6)
    expect(pile.text()).toBe('Show less')

    // From before GarageStack was there, so without a day: the oldest of all.
    await wrapper.find('.world-card__heading .btn').trigger('click')
    expect(names()[0]).toBe('On the road')
    expect(names()[5]).toBe('Sea level')

    const road = wrapper.findAll('.world-card .toggle-chip').find((c) => c.text() === 'Road')!
    await road.trigger('click')
    expect(names()).toHaveLength(2)
    expect(wrapper.find('.world-pile').exists()).toBe(false)
  })

  it('tells what a badge was for, and leads to its trip', async () => {
    const { wrapper } = await mountView()
    await wrapper.find('.world-badges__item').trigger('click')

    const dialog = wrapper.find('.badge-detail')
    expect(dialog.text()).toContain('The first trip to a town by the sea.')
    expect(dialog.text()).toContain('Den Haag')
    expect(dialog.find('a').attributes('href')).toContain('/map?trip=7')
  })

  it('keeps the part it shows in the address', async () => {
    const { wrapper, router } = await mountView()
    await wrapper.findAll('.my-world__tabs .toggle-chip')[1]!.trigger('click')
    await flushPromises()

    expect(router.currentRoute.value.hash).toBe('#passport')
    expect(wrapper.find('.world-passport').exists()).toBe(true)
  })

  it('reads on while the server has trips left, and gives up on one that reads none', async () => {
    vi.mocked(worldApi.get)
      .mockResolvedValueOnce(world({ tripsPending: 300 }))
      .mockResolvedValueOnce(world({ tripsPending: 150 }))
      .mockResolvedValue(world({ tripsPending: 150 }))
    const { wrapper } = await mountView()

    expect(worldApi.get).toHaveBeenCalledTimes(3)
    expect(wrapper.text()).toContain('150 to go')
  })

  it('looks up towns until none are left, showing them as they come', async () => {
    vi.mocked(worldApi.get)
      .mockResolvedValueOnce(world({ towns: [], placesPending: true }))
      .mockResolvedValue(world())
    vi.mocked(worldApi.lookUp)
      .mockResolvedValueOnce({ available: true, found: 3, pending: true })
      .mockResolvedValue(nothingLeft)
    const { wrapper } = await mountView('/my-world#passport')

    expect(worldApi.lookUp).toHaveBeenCalledTimes(2)
    expect(wrapper.findAll('.town-stamp').length).toBeGreaterThan(0)
  })

  it('looks nothing up with place names switched off', async () => {
    useUiSettingsStore().placeNamesEnabled = false
    await mountView()
    expect(worldApi.lookUp).not.toHaveBeenCalled()
  })

  it('stops asking a map service that does not answer', async () => {
    vi.useFakeTimers()
    vi.mocked(worldApi.lookUp).mockResolvedValue({ available: true, found: 0, pending: true })
    await mountView()
    await vi.advanceTimersByTimeAsync(60_000)
    expect(vi.mocked(worldApi.lookUp).mock.calls.length).toBeLessThan(6)
  })

  it('says why it could not load, and tries again', async () => {
    vi.mocked(worldApi.get).mockRejectedValueOnce(new ApiError(500, '/x'))
    const { wrapper } = await mountView()
    expect(wrapper.find('[role="alert"]').text()).toContain('Something went wrong on the server')

    await wrapper.find('[role="alert"] button').trigger('click')
    await flushPromises()
    expect(wrapper.find('.map-stub').exists()).toBe(true)
  })

  it('starts with an invitation for a car without trips', async () => {
    vi.mocked(worldApi.get).mockResolvedValue(world({ areas: [], towns: [], feats: [] }))
    const { wrapper } = await mountView()
    expect(wrapper.find('.empty-state').text()).toContain('Your world starts with the first one')
  })
})

describe('the passport', () => {
  it('puts visits before passages, and shows the first beside the stamps', async () => {
    const { wrapper } = await mountView('/my-world#passport')

    const names = wrapper
      .findAll('.world-passport__stamps button')
      .map((b) => b.attributes('aria-label'))
    expect(names).toEqual(['Delft, visited once', 'Leiden, passed through'])
    expect(wrapper.find('.town-detail__name').text()).toBe('Delft')
    expect(wrapper.find('.town-map__outline').exists()).toBe(true)
    expect(wrapper.find('.town-detail').text()).toContain('By how long the car stayed: Visit.')
  })

  it('opens a town in a dialog on a narrow screen', async () => {
    setWide(false)
    const { wrapper } = await mountView('/my-world#passport')
    expect(wrapper.find('.town-detail').exists()).toBe(false)

    await wrapper.findAll('.world-passport__stamps button')[1]!.trigger('click')
    expect(wrapper.find('[role="dialog"] .town-detail__name').text()).toBe('Leiden')
  })

  it('saves a correction with the note, and a note with the correction', async () => {
    vi.mocked(worldApi.get).mockResolvedValue(
      world({ towns: [town({ kindIsManual: true, note: 'Blue tiles' })] }),
    )
    const setTown = vi.spyOn(worldApi, 'setTown').mockResolvedValue()
    const { wrapper } = await mountView('/my-world#passport')

    const kinds = wrapper.findAll('.town-detail .toggle-chip')
    await kinds[2]!.trigger('click')
    await flushPromises()
    expect(setTown).toHaveBeenLastCalledWith(VIN, 1, 'passage', 'Blue tiles')
    expect(worldApi.get).toHaveBeenCalledTimes(2)
    await kinds[0]!.trigger('click')
    expect(setTown).toHaveBeenLastCalledWith(VIN, 1, null, 'Blue tiles')
    await flushPromises()

    await wrapper.find('textarea').setValue('  Pottery ')
    await wrapper.find('textarea').trigger('change')
    expect(setTown).toHaveBeenLastCalledWith(VIN, 1, 'visit', 'Pottery')
  })

  it('starts a collection at a town, adds and removes towns and shows only its own', async () => {
    const made = { id: 5, name: 'Old towns', townIds: [2] }
    vi.spyOn(worldApi, 'addCollection').mockResolvedValue(made)
    const setCollection = vi.spyOn(worldApi, 'setCollection').mockResolvedValue(made)
    const { wrapper } = await mountView('/my-world#passport')
    vi.mocked(worldApi.get).mockResolvedValue(world({ collections: [made] }))

    expect(wrapper.find('.world-passport__collections').exists()).toBe(false)
    await wrapper
      .findAll('.town-detail .btn')
      .find((button) => button.text() === 'New collection')!
      .trigger('click')
    await wrapper.find('.town-detail__form input').setValue(' Old towns ')
    await wrapper.find('.town-detail__form').trigger('submit')
    await flushPromises()
    expect(worldApi.addCollection).toHaveBeenCalledWith(VIN, 'Old towns', [1])

    await wrapper
      .findAll('.town-detail .toggle-chip')
      .find((chip) => chip.text() === 'Old towns')!
      .trigger('click')
    expect(setCollection).toHaveBeenCalledWith(VIN, 5, 'Old towns', [2, 1])

    await wrapper.find('.world-passport__collections .toggle-chip').trigger('click')
    expect(wrapper.findAll('.world-passport__stamps button')).toHaveLength(1)
    expect(wrapper.find('.town-detail__name').text()).toBe('Leiden')
  })

  it('stays short: a few stamps with the others as a pile, and a few of a town’s trips', async () => {
    setWide(false)
    const trips = [1, 2, 3, 4, 5].map((id) => ({
      id,
      startedAt: '2026-12-12T09:00:00Z',
      distanceKm: 10,
    }))
    vi.mocked(worldApi.get).mockResolvedValue(
      world({
        towns: Array.from({ length: 7 }, (_, i) => town({ id: i + 1, inkIndex: i, trips })),
      }),
    )
    const { wrapper } = await mountView('/my-world#passport')
    const stamps = () => wrapper.findAll('.world-passport__stamps button')
    expect(stamps()).toHaveLength(4)
    expect(wrapper.find('.world-pile').text()).toContain('3 more towns')
    await wrapper.find('.world-pile').trigger('click')
    expect(stamps()).toHaveLength(7)

    await stamps()[0]!.trigger('click')
    expect(wrapper.findAll('.town-detail__trip')).toHaveLength(3)
    await wrapper
      .findAll('.town-detail .btn')
      .find((button) => button.text() === 'Show more')!
      .trigger('click')
    expect(wrapper.findAll('.town-detail__trip')).toHaveLength(5)
  })

  it('marks a town that was come back to, and one the map has no outline of', async () => {
    vi.mocked(worldApi.get).mockResolvedValue(
      world({ towns: [town({ visits: 4, outline: null, regionCode: '10', region: null })] }),
    )
    const { wrapper } = await mountView('/my-world#passport')
    const drawn = wrapper.find('.world-passport__stamps .town-stamp')
    expect(drawn.find('.town-stamp__count').text()).toBe('4×')
    // The country stands in for a region it does not have.
    expect(drawn.text()).toContain('NETHERLANDS')
    expect(wrapper.find('.town-map').exists()).toBe(false)
  })

  it('leaves what is being typed alone while the page reads again', async () => {
    vi.useFakeTimers()
    let answer: (value: unknown) => void = () => undefined
    vi.mocked(worldApi.lookUp)
      .mockReturnValueOnce(new Promise((resolve) => (answer = resolve as typeof answer)))
      .mockResolvedValue(nothingLeft)
    const { wrapper } = await mountView('/my-world#passport')
    await wrapper.find('textarea').setValue('Half a sent')

    vi.mocked(worldApi.get).mockResolvedValue(world({ towns: [town(), town({ id: 9 })] }))
    answer({ available: true, found: 3, pending: true })
    await flushPromises()
    expect(wrapper.findAll('.world-passport__stamps button')).toHaveLength(2)
    expect(wrapper.find<HTMLTextAreaElement>('textarea').element.value).toBe('Half a sent')
  })

  it('builds a change from what the one before it left', async () => {
    const setTown = vi.spyOn(worldApi, 'setTown').mockResolvedValue()
    const { wrapper } = await mountView('/my-world#passport')
    vi.mocked(worldApi.get).mockResolvedValue(world({ towns: [town({ note: 'Pottery' })] }))

    // The note is still on its way when the chip is pressed. Setting it is a change event too.
    await wrapper.find('textarea').setValue('Pottery')
    await wrapper.findAll('.town-detail .toggle-chip')[2]!.trigger('click')
    await flushPromises()
    expect(setTown.mock.calls).toEqual([
      [VIN, 1, null, 'Pottery'],
      [VIN, 1, 'passage', 'Pottery'],
    ])
  })

  it('puts a photo with the town it was picked for, whatever is open by then', async () => {
    let ready: (photo: Blob) => void = () => undefined
    vi.mocked(shrinkPhoto).mockReturnValueOnce(new Promise((resolve) => (ready = resolve)))
    const setPhoto = vi.spyOn(worldApi, 'setTownPhoto').mockResolvedValue({ photoId: 3 })
    const { wrapper } = await mountView('/my-world#passport')
    const field = wrapper.find('input[type="file"]')
    Object.defineProperty(field.element, 'files', { value: [new Blob(['x'])] })
    await field.trigger('change')

    await wrapper.findAll('.world-passport__stamps button')[1]!.trigger('click')
    expect(wrapper.find('.town-detail__name').text()).toBe('Leiden')
    const small = new Blob(['y'])
    ready(small)
    await flushPromises()
    expect(setPhoto).toHaveBeenCalledWith(VIN, 1, small)
  })
})

describe('the album', () => {
  async function openStamp() {
    const mounted = await mountView('/my-world#album')
    await mounted.wrapper.find('.world-album__stamps button').trigger('click')
    return mounted
  }

  it('calls a stamp by where the trip went until it is given a title', async () => {
    const setStamp = vi.spyOn(worldApi, 'setStamp').mockResolvedValue()
    const { wrapper } = await openStamp()
    expect(wrapper.find('.world-album__stamps button').attributes('aria-label')).toBe(
      'Stamp: Den Haag',
    )

    const title = wrapper.find('.stamp-detail input[type="text"]')
    await title.setValue('Herring')
    await title.trigger('change')
    // The style it earned stays no choice, so it follows the trip.
    expect(setStamp).toHaveBeenCalledWith(VIN, 7, 'Herring', null)
  })

  it('offers only the styles the trips earned', async () => {
    const setStamp = vi.spyOn(worldApi, 'setStamp').mockResolvedValue()
    const { wrapper } = await openStamp()
    const styles = wrapper.findAll('.stamp-style input')
    expect(styles.map((s) => s.attributes('value'))).toEqual(['classic', 'coast', 'night'])

    await styles[2]!.trigger('change')
    expect(setStamp).toHaveBeenCalledWith(VIN, 7, null, 'night')
  })

  it('puts a photo on it once the browser made it small, and says so when it cannot', async () => {
    const setPhoto = vi.spyOn(worldApi, 'setStampPhoto').mockResolvedValue({ photoId: 3 })
    const { wrapper } = await openStamp()
    const field = wrapper.find('input[type="file"]')
    const pick = async () => {
      Object.defineProperty(field.element, 'files', {
        value: [new Blob(['x'])],
        configurable: true,
      })
      await field.trigger('change')
      await flushPromises()
    }

    vi.mocked(shrinkPhoto).mockResolvedValueOnce(null)
    await pick()
    expect(setPhoto).not.toHaveBeenCalled()
    expect(wrapper.find('.world-photo [role="alert"]').exists()).toBe(true)

    const small = new Blob(['y'], { type: 'image/jpeg' })
    vi.mocked(shrinkPhoto).mockResolvedValueOnce(small)
    await pick()
    expect(setPhoto).toHaveBeenCalledWith(VIN, 7, small)
  })

  it('takes a stamp out at the second tap', async () => {
    const takeOut = vi.spyOn(worldApi, 'takeOutStamp').mockResolvedValue()
    const { wrapper } = await openStamp()
    await wrapper.find('.stamp-detail__actions button').trigger('click')
    expect(takeOut).not.toHaveBeenCalled()
    await wrapper.find('.stamp-detail__actions button').trigger('click')
    await flushPromises()
    expect(takeOut).toHaveBeenCalledWith(VIN, 7)
    expect(wrapper.find('.stamp-detail').exists()).toBe(false)
  })

  it('leaves the stamp opened meanwhile alone when another is on its way out', async () => {
    let done: () => void = () => undefined
    vi.spyOn(worldApi, 'takeOutStamp').mockReturnValue(new Promise((resolve) => (done = resolve)))
    vi.mocked(worldApi.album).mockResolvedValue(
      album({ stamps: [stamp(), stamp({ tripId: 8, town: 'Delft' })] }),
    )
    const { wrapper } = await openStamp()
    const button = () => wrapper.find('.stamp-detail__actions button')
    await button().trigger('click')
    await button().trigger('click')

    await wrapper.findAll('.world-album__stamps button')[1]!.trigger('click')
    done()
    await flushPromises()
    expect(wrapper.find('.stamp-detail__reason').text()).toBe('The first visit to Delft')
  })

  it('tells why a trip is there, and leaves out one that is only for a badge in the other unit', async () => {
    useUiSettingsStore().units = { ...useUiSettingsStore().units, distance: 'km' }
    const badge = (value: number, unit: 'km' | 'mi') => feat({ kind: 'distance', value, unit })
    vi.mocked(worldApi.album).mockResolvedValue(
      album({
        stamps: [
          stamp({ tripId: 1 }),
          stamp({ tripId: 2, reason: 'badge', badges: [badge(1000, 'mi')] }),
          stamp({ tripId: 3, reason: 'badge', badges: [badge(1000, 'mi'), badge(5000, 'km')] }),
        ],
      }),
    )
    const { wrapper } = await mountView('/my-world#album')
    const stamps = wrapper.findAll('.world-album__stamps button')
    expect(stamps).toHaveLength(2)

    await stamps[0]!.trigger('click')
    expect(wrapper.find('.stamp-detail__reason').text()).toBe('The first visit to Den Haag')
    await stamps[1]!.trigger('click')
    expect(wrapper.find('.stamp-detail__reason').text()).toBe('Badge: Over the hills')
  })

  it('explains itself while empty', async () => {
    vi.mocked(worldApi.album).mockResolvedValue(album({ stamps: [] }))
    const { wrapper } = await mountView('/my-world#album')
    expect(wrapper.find('.empty-state').text()).toContain('come in by themselves')
  })
})
