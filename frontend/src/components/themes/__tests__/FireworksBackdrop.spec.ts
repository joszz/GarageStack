import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { mount } from '@vue/test-utils'
import { nextTick } from 'vue'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en'
import { useFireworksStore } from '@/stores/fireworks'
import { useUiSettingsStore } from '@/stores/settingsUi'
import type { Cue } from '@/themes/fireworks/simulation'
import FireworksBackdrop from '../FireworksBackdrop.vue'

// What was played, and the player's own word that the sky is empty again.
const player = vi.hoisted(() => ({
  shows: [] as Cue[][],
  stops: 0,
  finish: () => {},
}))
vi.mock('@/themes/fireworks/player', () => ({
  FireworksPlayer: class {
    constructor(_canvas: unknown, _colors: unknown, _additive: unknown, onIdle: () => void) {
      player.finish = onIdle
    }
    play = (cues: Cue[]) => player.shows.push(cues)
    stop = () => player.stops++
    resize = () => {}
    recolor = () => {}
  },
}))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

function mountAt(now: Date, moves = true) {
  vi.setSystemTime(now)
  const settings = useUiSettingsStore()
  settings.theme = 'new-year'
  settings.themeEffects = moves
  return mount(FireworksBackdrop, { global: { plugins: [i18n] } })
}

const texts = () => player.shows.flat().flatMap((cue) => cue.text ?? [])

describe('FireworksBackdrop', () => {
  beforeEach(() => {
    vi.useFakeTimers()
    localStorage.clear()
    setActivePinia(createPinia())
    player.shows = []
    player.stops = 0
  })

  afterEach(() => {
    vi.restoreAllMocks()
    vi.useRealTimers()
  })

  it('opens with a few, and goes on behind the page now and then', () => {
    const wrapper = mountAt(new Date(2026, 6, 1, 12))
    expect(player.shows).toHaveLength(1)

    player.finish()
    vi.advanceTimersByTime(25_000)
    expect(player.shows).toHaveLength(2)
    expect(wrapper.get('canvas').classes()).not.toContain('fireworks--front')
    wrapper.unmount()
  })

  it('stands still when the effect is off, until someone asks', async () => {
    const wrapper = mountAt(new Date(2026, 6, 1, 12), false)
    vi.advanceTimersByTime(60_000)
    expect(player.shows).toHaveLength(0)
    expect(wrapper.find('.night-sky--twinkling').exists()).toBe(false)

    useFireworksStore().launch()
    await nextTick()
    expect(player.shows).toHaveLength(1)
    expect(wrapper.get('canvas').classes()).toContain('fireworks--front')

    player.finish()
    await nextTick()
    expect(wrapper.get('canvas').classes()).not.toContain('fireworks--front')
    wrapper.unmount()
  })

  it('counts down the last ten seconds, then greets the new year once', async () => {
    const wrapper = mountAt(new Date(2026, 11, 31, 23, 59, 48))
    await vi.advanceTimersByTimeAsync(11_900)
    expect(texts()).toEqual(['10', '9', '8', '7', '6', '5', '4', '3', '2', '1'])
    expect(wrapper.find('.fireworks-greeting').exists()).toBe(false)

    await vi.advanceTimersByTimeAsync(1000)
    expect(wrapper.get('[role="status"]').text()).toBe('Happy New Year!')
    expect(texts().slice(10)).toEqual(['2027', '2027'])

    await vi.advanceTimersByTimeAsync(60_000)
    expect(texts()).toHaveLength(12)
    wrapper.unmount()
  })

  it('greets whoever first looks within the hour, but not the next morning', () => {
    mountAt(new Date(2027, 0, 1, 0, 40)).unmount()
    expect(texts()).toEqual(['2027', '2027'])

    player.shows = []
    mountAt(new Date(2027, 0, 1, 9)).unmount()
    expect(texts()).toEqual([])
  })

  it('stops while nobody looks at the page', () => {
    const wrapper = mountAt(new Date(2026, 6, 1, 12))
    vi.spyOn(document, 'hidden', 'get').mockReturnValue(true)
    document.dispatchEvent(new Event('visibilitychange'))
    expect(player.stops).toBe(1)

    player.finish()
    vi.advanceTimersByTime(60_000)
    expect(player.shows).toHaveLength(1)
    wrapper.unmount()
    expect(vi.getTimerCount()).toBe(0)
  })
})
