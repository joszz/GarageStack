import { afterEach, describe, expect, it, vi } from 'vitest'
import {
  dutchTranslation,
  translateDutch,
  translationLink,
  type TranslatorFactory,
} from '../translator'

function browserTranslator(overrides: Partial<TranslatorFactory> = {}) {
  const destroy = vi.fn<() => void>()
  const factory: TranslatorFactory = {
    availability: vi.fn<TranslatorFactory['availability']>().mockResolvedValue('available'),
    create: vi.fn<TranslatorFactory['create']>().mockResolvedValue({
      translate: (text) => Promise.resolve(`[${text}]`),
      destroy,
    }),
    ...overrides,
  }
  vi.stubGlobal('Translator', factory)
  return { factory, destroy }
}

afterEach(() => vi.unstubAllGlobals())

describe('translator', () => {
  it('cannot translate in a browser without a translator, or one that fails to say', async () => {
    expect(await dutchTranslation('en')).toBe('unavailable')
    await expect(translateDutch(['Rem'], 'en')).rejects.toThrow('no translator')

    browserTranslator({ availability: () => Promise.reject(new Error('not allowed')) })
    expect(await dutchTranslation('en')).toBe('unavailable')
  })

  it('asks for the language without its country, and lets go of the translator after', async () => {
    const { factory, destroy } = browserTranslator()

    expect(await dutchTranslation('pt-PT')).toBe('available')
    const translations = await translateDutch(['Rem', 'Stuur'], 'pt-PT')

    expect(factory.create).toHaveBeenCalledWith({ sourceLanguage: 'nl', targetLanguage: 'pt' })
    expect([...translations]).toEqual([
      ['Rem', '[Rem]'],
      ['Stuur', '[Stuur]'],
    ])
    expect(destroy).toHaveBeenCalledOnce()
  })

  it('links to a translation of the text', () => {
    const link = new URL(translationLink('Rem & stuur\n\nDe dealer', 'fr'))

    expect(link.hostname).toBe('translate.google.com')
    expect(link.searchParams.get('sl')).toBe('nl')
    expect(link.searchParams.get('tl')).toBe('fr')
    expect(link.searchParams.get('text')).toBe('Rem & stuur\n\nDe dealer')
  })
})
