import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en'
import type { UpdateInfo } from '@/services/updatesApi'
import { useUpdateNotice } from '@/composables/useUpdateNotice'
import AppMeta from '../AppMeta.vue'

const appVersion = vi.hoisted(() => ({ value: null as string | null }))
const { get } = vi.hoisted(() => ({ get: vi.fn<() => Promise<UpdateInfo>>() }))

vi.mock('@/services/updatesApi', () => ({ updatesApi: { get } }))
vi.mock('@/utils/appVersion', () => ({
  get APP_VERSION() {
    return appVersion.value
  },
}))
vi.mock('../WhatsNewModal.vue', () => ({
  default: {
    props: ['open'],
    emits: ['close'],
    template: '<div class="modal" :data-open="open" />',
  },
}))

const NOTHING: UpdateInfo = { updateAvailable: false, latestVersion: null, releaseUrl: null }
const NEWER: UpdateInfo = {
  updateAvailable: true,
  latestVersion: '0.9.3',
  releaseUrl: 'https://github.com/joszz/GarageStack/releases/tag/v0.9.3',
}

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

function mountMeta() {
  return mount(AppMeta, { global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } } })
}

describe('AppMeta', () => {
  beforeEach(async () => {
    localStorage.clear()
    appVersion.value = null
    // The notice is shared by the whole app: back to none.
    get.mockReset().mockResolvedValue(NOTHING)
    await useUpdateNotice().refresh()
  })

  it('names the year it is', () => {
    vi.useFakeTimers({ now: new Date(2027, 5, 1), toFake: ['Date'] })
    try {
      expect(mountMeta().get('a.app-meta__copyright').text()).toBe('© 2027 GarageStack')
    } finally {
      vi.useRealTimers()
    }
  })

  it("links the copyright to the project's website, in a new tab", () => {
    const link = mountMeta().get('a.app-meta__copyright')

    expect(link.attributes('href')).toBe('https://joszz.github.io/GarageStack/')
    expect(link.attributes('target')).toBe('_blank')
    expect(link.attributes('rel')).toBe('noopener')
  })

  it("opens what's new from the version", async () => {
    appVersion.value = 'v0.5.0'
    const wrapper = mountMeta()
    const button = wrapper.get('.app-meta__version')
    expect(button.text()).toBe("v0.5.0: What's new")

    await button.trigger('click')
    await vi.waitFor(() => expect(wrapper.find('.modal').attributes('data-open')).toBe('true'))
  })

  it("offers what's new by name when no version was injected", () => {
    expect(mountMeta().get('.app-meta__version').text()).toBe("What's new")
  })

  it('offers a newer release when the API found one, and opens what is in it', async () => {
    appVersion.value = 'v0.9.2'
    get.mockResolvedValue(NEWER)
    const wrapper = mountMeta()
    await flushPromises()

    const button = wrapper.get('.app-meta__version--newer')
    expect(button.text()).toBe('v0.9.2: GarageStack v0.9.3 is available: read what changed')
    expect(button.attributes('title')).toBe('GarageStack v0.9.3 is available: read what changed')
    expect(wrapper.findAll('button')).toHaveLength(1)
    await button.trigger('click')
    await vi.waitFor(() => expect(wrapper.find('.modal').attributes('data-open')).toBe('true'))
  })

  it('offers nothing while the running version is the latest, or when the API cannot be asked', async () => {
    const latest = mountMeta()
    await flushPromises()
    expect(latest.find('.app-meta__version--newer').exists()).toBe(false)

    get.mockRejectedValue(new Error('offline'))
    const offline = mountMeta()
    await flushPromises()
    expect(offline.find('.app-meta__version--newer').exists()).toBe(false)
  })

  it('shows the newer release, not the update before it, when both apply', async () => {
    appVersion.value = 'v0.5.0'
    mountMeta()
    appVersion.value = 'v0.6.0'
    get.mockResolvedValue(NEWER)
    const wrapper = mountMeta()
    await flushPromises()

    expect(wrapper.find('.app-meta__version--newer').exists()).toBe(true)
    expect(wrapper.find('.app-meta__dot').exists()).toBe(false)
  })

  it('marks the version after an update, until its news has been opened', async () => {
    appVersion.value = 'v0.5.0'
    expect(mountMeta().find('.app-meta__dot').exists()).toBe(false)

    appVersion.value = 'v0.6.0'
    const wrapper = mountMeta()
    expect(wrapper.get('.app-meta__dot').text()).toBe(en.updates.justUpdated)

    await wrapper.get('.app-meta__version').trigger('click')
    await flushPromises()
    expect(wrapper.find('.app-meta__dot').exists()).toBe(false)
    expect(mountMeta().find('.app-meta__dot').exists()).toBe(false)
  })
})
