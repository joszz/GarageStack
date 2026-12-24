import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { dutchTranslation, translateDutch } from '@/services/translator'
import { useRecallTextStore } from '../recallTexts'

vi.mock('@/services/translator', () => ({
  dutchTranslation: vi.fn<typeof dutchTranslation>(),
  translateDutch: vi.fn<typeof translateDutch>(),
}))

const available = vi.mocked(dutchTranslation)
const translate = vi.mocked(translateDutch)

beforeEach(() => {
  setActivePinia(createPinia())
  vi.clearAllMocks()
  available.mockResolvedValue('available')
  translate.mockImplementation((texts, locale) =>
    Promise.resolve(new Map(texts.map((text) => [text, `${locale}: ${text}`]))),
  )
})

describe('recall texts', () => {
  it('translates at once where the browser has the language', async () => {
    const store = useRecallTextStore()

    await store.prepare(['Rem'], 'en')

    expect(store.status).toBe('translated')
    expect(store.translations.get('Rem')).toBe('en: Rem')
  })

  it('asks first where the language has to be fetched', async () => {
    available.mockResolvedValue('downloadable')
    const store = useRecallTextStore()

    await store.prepare(['Rem'], 'en')
    expect(store.status).toBe('offered')
    expect(translate).not.toHaveBeenCalled()

    await store.translate()
    expect(store.status).toBe('translated')
  })

  it('leaves the texts in Dutch for a Dutch reader, and where it cannot be done', async () => {
    const store = useRecallTextStore()
    await store.prepare(['Rem'], 'nl')
    expect(available).not.toHaveBeenCalled()
    expect(store.status).toBe('original')

    available.mockResolvedValue('unavailable')
    await store.prepare(['Rem'], 'en')
    expect(store.status).toBe('original')

    vi.spyOn(console, 'warn').mockImplementation(() => {})
    available.mockResolvedValue('available')
    translate.mockRejectedValue(new Error('no room for the language'))
    await store.prepare(['Rem'], 'fr')
    expect(store.status).toBe('original')
  })

  it('does the same texts once, and drops an answer for a language left since', async () => {
    const store = useRecallTextStore()
    let finish = () => {}
    translate.mockImplementationOnce(
      () => new Promise((resolve) => (finish = () => resolve(new Map([['Rem', 'late']])))),
    )

    const first = store.prepare(['Rem'], 'en')
    await vi.waitFor(() => expect(store.status).toBe('translating'))
    await store.prepare(['Rem'], 'en')
    expect(translate).toHaveBeenCalledOnce()

    await store.prepare(['Rem'], 'fr')
    finish()
    await first

    expect(store.translations.get('Rem')).toBe('fr: Rem')
  })
})
