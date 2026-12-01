import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import AppMeta from '../AppMeta.vue'

const appVersion = vi.hoisted(() => ({ value: null as string | null }))

const update = vi.hoisted(() => ({
  fails: false,
  answer: { updateAvailable: false, latestVersion: null, releaseUrl: null } as {
    updateAvailable: boolean
    latestVersion: string | null
    releaseUrl: string | null
  },
}))

vi.mock('@/services/updatesApi', () => ({
  updatesApi: {
    get: () =>
      update.fails ? Promise.reject(new Error('offline')) : Promise.resolve(update.answer),
  },
}))

vi.mock('@/utils/appVersion', () => ({
  get APP_VERSION() {
    return appVersion.value
  },
}))

const i18n = createI18n({ legacy: false, locale: 'en', missingWarn: false, fallbackWarn: false })

function mountMeta() {
  return mount(AppMeta, { global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } } })
}

describe('AppMeta', () => {
  beforeEach(() => {
    appVersion.value = null
    update.fails = false
    update.answer = { updateAvailable: false, latestVersion: null, releaseUrl: null }
  })

  it('separates the project name and version with a space', () => {
    appVersion.value = 'v0.5.0'
    expect(mountMeta().get('.app-meta__copyright').text()).toBe('© 2026 GarageStack v0.5.0')
  })

  it('shows only the project name when no version was injected', () => {
    expect(mountMeta().get('.app-meta__copyright').text()).toBe('© 2026 GarageStack')
  })

  it("links the copyright to the project's website, in a new tab", () => {
    const link = mountMeta().get('a.app-meta__copyright')

    expect(link.attributes('href')).toBe('https://joszz.github.io/GarageStack/')
    expect(link.attributes('target')).toBe('_blank')
    expect(link.attributes('rel')).toBe('noopener')
  })

  it('links to a newer release when the API found one', async () => {
    update.answer = {
      updateAvailable: true,
      latestVersion: '0.9.3',
      releaseUrl: 'https://github.com/joszz/GarageStack/releases/tag/v0.9.3',
    }
    const wrapper = mountMeta()
    await flushPromises()

    const link = wrapper.get('a.app-meta__update')
    expect(link.attributes('href')).toBe('https://github.com/joszz/GarageStack/releases/tag/v0.9.3')
    expect(link.attributes('rel')).toContain('noopener')
  })

  it('shows no update link while the running version is the latest', async () => {
    const wrapper = mountMeta()
    await flushPromises()

    expect(wrapper.find('a.app-meta__update').exists()).toBe(false)
  })

  // The API builds the link itself; a link anywhere else is not followed regardless.
  it('ignores a release link that does not point at GitHub', async () => {
    update.answer = {
      updateAvailable: true,
      latestVersion: '0.9.3',
      releaseUrl: 'https://example.com/v0.9.3',
    }
    const wrapper = mountMeta()
    await flushPromises()

    expect(wrapper.find('a.app-meta__update').exists()).toBe(false)
  })

  it('shows nothing when the API cannot be asked', async () => {
    update.fails = true
    const wrapper = mountMeta()
    await flushPromises()

    expect(wrapper.find('a.app-meta__update').exists()).toBe(false)
  })
})
