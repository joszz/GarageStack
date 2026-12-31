import { describe, it, expect, afterEach, vi } from 'vitest'
import { nextTick } from 'vue'
import { i18n } from '@/i18n'

/** A fresh i18n module, so each test starts with only English loaded. */
async function freshI18n() {
  vi.resetModules()
  return import('@/i18n')
}

describe('i18n', () => {
  afterEach(() => {
    i18n.global.locale.value = 'en'
    vi.doUnmock('@/locales/nl')
    vi.restoreAllMocks()
  })

  it('names the interface language on the page', async () => {
    expect(document.documentElement.lang).toBe('en')

    i18n.global.locale.value = 'nl'
    await nextTick()

    expect(document.documentElement.lang).toBe('nl')
  })

  it.each([
    ['pt', 'pt-BR'],
    ['pt-PT', 'pt-PT'],
  ] as const)('names the %s interface as %s on the page', async (locale, lang) => {
    i18n.global.locale.value = locale
    await nextTick()

    expect(document.documentElement.lang).toBe(lang)
  })

  it.each([
    ['nl', 'Instellingen'],
    ['es', 'Ajustes'],
    ['fr', 'Réglages'],
    ['pt', 'Configurações'],
    ['pt-PT', 'Definições'],
  ] as const)(
    'ships English only, and fetches %s the first time it is chosen',
    async (locale, title) => {
      const fresh = await freshI18n()
      expect(fresh.i18n.global.availableLocales).toEqual(['en'])

      await fresh.setLocale(locale)

      expect(fresh.i18n.global.locale.value).toBe(locale)
      expect(fresh.i18n.global.t('settings.title')).toBe(title)
    },
  )

  it('keeps the language chosen last when an earlier download finishes after it', async () => {
    const fresh = await freshI18n()

    const dutch = fresh.setLocale('nl')
    await fresh.setLocale('en')
    await dutch

    expect(fresh.i18n.global.locale.value).toBe('en')
    // Downloaded all the same, so choosing it again is instant.
    expect(fresh.i18n.global.availableLocales).toContain('nl')
  })

  it('stays in the current language when the messages cannot be fetched', async () => {
    vi.doMock('@/locales/nl', () => {
      throw new Error('offline')
    })
    vi.spyOn(console, 'warn').mockImplementation(() => {})
    const fresh = await freshI18n()

    await fresh.setLocale('nl')

    expect(fresh.i18n.global.locale.value).toBe('en')
    expect(console.warn).toHaveBeenCalled()
  })
})
