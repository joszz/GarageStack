import { beforeEach, describe, expect, it, vi } from 'vitest'
import { enableAutoUnmount, flushPromises, mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en'
import pt from '@/locales/pt'
import type { Release, UpdateInfo, UpdateOverview } from '@/services/updatesApi'
import { useUpdateNotice } from '@/composables/useUpdateNotice'
import { KOFI_URL, SPONSORS_URL } from '@/utils/projectLinks'
import WhatsNewModal from '../WhatsNewModal.vue'

const { get, releases, check } = vi.hoisted(() => ({
  get: vi.fn<() => Promise<UpdateInfo>>(),
  releases: vi.fn<() => Promise<UpdateOverview>>(),
  check: vi.fn<() => Promise<UpdateOverview>>(),
}))
vi.mock('@/services/updatesApi', () => ({ updatesApi: { get, releases, check } }))

const release = (version: string, age: Release['age'], values: Partial<Release> = {}): Release => ({
  version,
  age,
  title: null,
  publishedAt: '2026-12-28T21:11:40Z',
  url: `https://github.com/joszz/GarageStack/releases/tag/v${version}`,
  intro: [],
  sections: [],
  ...values,
})

const item = (text: string) => ({ kind: 'item' as const, text })

const NEWEST = release('0.45.1', 'newer', {
  title: 'Zero Chill',
  sections: [{ kind: 'fixes', heading: null, notes: [item('**A false 0 °C** no longer counts')] }],
})
const BETWEEN = release('0.45.0', 'newer', {
  sections: [
    { kind: 'upgrade', heading: null, notes: [item('One database migration')] },
    { kind: 'features', heading: null, notes: [item('Skip one climate run')] },
  ],
})
const INSTALLED = release('0.44.0', 'installed', {
  sections: [
    { kind: 'upgrade', heading: null, notes: [item('An older migration')] },
    { kind: 'other', heading: 'Known issues', notes: [item('One')] },
  ],
})

const AVAILABLE: UpdateOverview = {
  status: 'available',
  installedVersion: '0.44.0',
  latestVersion: '0.45.1',
  checkedAt: new Date().toISOString(),
  checkFailed: false,
  releases: [NEWEST, BETWEEN, INSTALLED],
  incomplete: false,
}
const UP_TO_DATE: UpdateOverview = {
  ...AVAILABLE,
  status: 'upToDate',
  latestVersion: '0.44.0',
  releases: [INSTALLED, release('0.43.0', 'older')],
}
const NONE: UpdateOverview = {
  status: 'off',
  installedVersion: '0.44.0',
  latestVersion: null,
  checkedAt: null,
  checkFailed: false,
  releases: [],
  incomplete: false,
}

enableAutoUnmount(beforeEach)

beforeEach(() => {
  get
    .mockReset()
    .mockResolvedValue({ updateAvailable: false, latestVersion: null, releaseUrl: null })
  releases.mockReset().mockResolvedValue(AVAILABLE)
  check.mockReset()
})

async function render(locale: 'en' | 'pt' = 'en') {
  const i18n = createI18n({ legacy: false, locale, messages: { en, pt } })
  const wrapper = mount(WhatsNewModal, {
    props: { open: true },
    global: { plugins: [i18n], stubs: { Teleport: true, FontAwesomeIcon: true } },
  })
  await flushPromises()
  return wrapper
}

type Wrapper = Awaited<ReturnType<typeof render>>
const opened = (wrapper: Wrapper) =>
  wrapper
    .findAll('details')
    .filter((item) => item.element.open)
    .map((item) => item.get('.release-item__version').text())

describe('WhatsNewModal', () => {
  it('sets the two versions side by side and lists every release in between', async () => {
    const wrapper = await render()

    expect(wrapper.findAll('.whats-new__version dd').map((dd) => dd.text())).toEqual([
      'v0.44.0',
      'v0.45.1',
    ])
    expect(wrapper.text()).toContain('2 newer releases')
    expect(wrapper.findAll('.release-item__version').map((v) => v.text())).toEqual([
      'v0.45.1',
      'v0.45.0',
      'v0.44.0',
    ])
    expect(opened(wrapper)).toEqual(['v0.45.1'])
  })

  it('gathers the upgrade notes of the newer releases on top, and says them only there', async () => {
    const wrapper = await render()

    const upgrade = wrapper.get('.whats-new__upgrade')
    expect(upgrade.text()).toContain('v0.45.0')
    expect(upgrade.text()).toContain('One database migration')
    expect(upgrade.text()).not.toContain('An older migration')
    const [, between, installed] = wrapper.findAll('details')
    expect(between!.text()).not.toContain('One database migration')
    // The installed release has no such place, so it keeps its own.
    expect(installed!.text()).toContain('An older migration')
  })

  it('draws the notes as text, and a heading it does not know as it was written', async () => {
    const wrapper = await render()

    expect(wrapper.get('details li strong').text()).toBe('A false 0 °C')
    expect(wrapper.get('details li').text()).toBe('A false 0 °C no longer counts')
    expect(wrapper.text()).toContain('Known issues')
  })

  it('opens the installed release when there is nothing newer', async () => {
    releases.mockResolvedValue(UP_TO_DATE)
    const wrapper = await render()

    expect(wrapper.text()).toContain(en.updates.upToDate)
    expect(wrapper.find('.whats-new__upgrade').exists()).toBe(false)
    expect(wrapper.text()).not.toContain(en.updates.howToUpdate)
    expect(opened(wrapper)).toEqual(['v0.44.0'])
    expect(wrapper.text()).toContain(en.updates.nothingToTell)
  })

  it('keeps the menu in step with what it learns', async () => {
    const { version } = useUpdateNotice()
    await render()
    expect(version.value).toBe('0.45.1')

    releases.mockResolvedValue(UP_TO_DATE)
    await render()
    expect(version.value).toBeNull()
  })

  // Reopening asks for the releases again, which would put the check's own answer aside.
  it('waits for a check that is still running when it is opened again', async () => {
    releases.mockResolvedValue(UP_TO_DATE)
    let answer!: (overview: UpdateOverview) => void
    check.mockReturnValue(new Promise((resolve) => (answer = resolve)))
    const wrapper = await render()
    await wrapper.get('.whats-new__check button').trigger('click')

    await wrapper.setProps({ open: false })
    await wrapper.setProps({ open: true })
    answer(AVAILABLE)
    await flushPromises()

    expect(releases).toHaveBeenCalledOnce()
    expect(wrapper.text()).toContain('v0.45.1')
    expect(useUpdateNotice().version.value).toBe('0.45.1')
  })

  it('folds the upgrade notes of all but the newest releases', async () => {
    const many = ['0.49.0', '0.48.0', '0.47.0', '0.46.0', '0.45.0'].map((version) =>
      release(version, 'newer', {
        sections: [{ kind: 'upgrade', heading: null, notes: [item(`Note of ${version}`)] }],
      }),
    )
    releases.mockResolvedValue({ ...AVAILABLE, releases: many })
    const wrapper = await render()

    const more = wrapper.get<HTMLDetailsElement>('.whats-new__upgrade-more')
    expect(more.element.open).toBe(false)
    expect(more.get('summary').text()).toBe('2 earlier releases with notes')
    expect(more.text()).toContain('Note of 0.46.0')
    expect(more.text()).not.toContain('Note of 0.47.0')
    // A release with nothing else says where its notes are.
    expect(wrapper.get('.release-item').text()).toContain(en.updates.onlyUpgradeNotes)
  })

  it('checks now and shows what that found', async () => {
    releases.mockResolvedValue(UP_TO_DATE)
    check.mockResolvedValue(AVAILABLE)
    const wrapper = await render()

    await wrapper.get('.whats-new__check button').trigger('click')
    await flushPromises()

    expect(wrapper.text()).toContain('v0.45.1')
  })

  it('says when GitHub did not answer, and how old what it shows is', async () => {
    check.mockResolvedValue({ ...AVAILABLE, checkFailed: true })
    const wrapper = await render()

    await wrapper.get('.whats-new__check button').trigger('click')
    await flushPromises()

    const status = wrapper.get('[role="status"]').text()
    expect(status).toContain(en.updates.checkFailed)
    expect(status).toContain(en.notifications.justNow)
    expect(wrapper.findAll('details')).toHaveLength(3)
  })

  it.each([
    ['off', en.updates.off, false],
    ['unversioned', en.updates.unversioned, false],
    ['unknown', en.updates.unknown, true],
  ] as const)('explains why it has nothing to list: %s', async (status, text, canCheck) => {
    releases.mockResolvedValue({ ...NONE, status })
    const wrapper = await render()

    expect(wrapper.text()).toContain(text)
    expect(wrapper.find('.whats-new__check button').exists()).toBe(canCheck)
  })

  it('says when the server cannot be asked, and tries again', async () => {
    releases.mockRejectedValueOnce(new Error('offline'))
    const wrapper = await render()
    expect(wrapper.get('[role="status"] .text-danger').text()).not.toBe('')

    await wrapper.get('.whats-new__check button').trigger('click')
    await flushPromises()

    expect(wrapper.findAll('.release-item')).toHaveLength(3)
    expect(wrapper.find('[role="status"] .text-danger').exists()).toBe(false)
  })

  it.each([
    ['an update is out', AVAILABLE],
    ['the server does not ask for releases', NONE],
  ])('offers both ways to donate when %s', async (_, overview) => {
    releases.mockResolvedValue(overview)
    const wrapper = await render()

    const links = wrapper.findAll('.whats-new__support a')
    expect(links.map((link) => link.attributes('href'))).toEqual([SPONSORS_URL, KOFI_URL])
    expect(links.map((link) => link.text())).toEqual(['GitHub Sponsors', 'Ko-fi'])
  })

  it('says that the notes are in English only to someone reading another language', async () => {
    expect((await render('pt')).text()).toContain(pt.updates.inEnglish)
    expect((await render('en')).text()).not.toContain(en.updates.inEnglish)
  })
})
