import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import nl from '@/locales/nl.json'
import { rdwInfo, recall } from '@/services/__tests__/rdwFixtures'
import { dutchTranslation, translateDutch } from '@/services/translator'
import { useRdwStore } from '@/stores/rdw'
import RdwDetails from '../RdwDetails.vue'

vi.mock('@/services/translator', async (original) => ({
  ...(await original<object>()),
  dutchTranslation: vi.fn<typeof dutchTranslation>(),
  translateDutch: vi.fn<typeof translateDutch>(),
}))

async function mountIn(locale: 'en' | 'nl') {
  const store = useRdwStore()
  store.available = true
  store.status = { licensePlate: 'HPK98B', info: rdwInfo() }
  const wrapper = mount(RdwDetails, {
    global: {
      plugins: [createI18n({ legacy: false, locale, messages: { en, nl } })],
      stubs: { FontAwesomeIcon: true },
    },
  })
  await flushPromises()
  return wrapper
}

beforeEach(() => {
  setActivePinia(createPinia())
  vi.mocked(dutchTranslation).mockResolvedValue('unavailable')
  vi.mocked(translateDutch).mockResolvedValue(new Map([[recall().risk!, 'It can catch fire.']]))
})

describe('RdwDetails', () => {
  it('links each recall to a translation where the browser has none', async () => {
    const wrapper = await mountIn('en')
    const link = new URL(wrapper.get('.rdw-recall__translate').attributes('href')!)

    expect(link.searchParams.get('text')).toContain(recall().repair)
    expect(wrapper.get('.rdw-recall__text [lang="nl"]').text()).toBe(recall().defect)
    expect(wrapper.find('button').exists()).toBe(false)
  })

  it('translates when asked, with the Dutch a click away', async () => {
    vi.mocked(dutchTranslation).mockResolvedValue('downloadable')
    const wrapper = await mountIn('en')
    expect(wrapper.find('.rdw-recall__translate').exists()).toBe(false)

    await wrapper.get('button').trigger('click')
    await flushPromises()
    expect(wrapper.get('.rdw-recall').text()).toContain('It can catch fire.')
    expect(wrapper.text()).toContain(en.rdw.translatedTexts)

    await wrapper.get('button').trigger('click')
    expect(wrapper.get('.rdw-recall').text()).toContain(recall().risk)
    expect(wrapper.text()).toContain(en.rdw.dutchTexts)
  })

  it('offers a Dutch reader nothing', async () => {
    const wrapper = await mountIn('nl')

    expect(wrapper.find('.rdw-recall__translate').exists()).toBe(false)
    expect(wrapper.find('button').exists()).toBe(false)
    expect(wrapper.find('[lang="nl"]').exists()).toBe(false)
    expect(wrapper.text()).toContain(recall().defect)
  })
})
