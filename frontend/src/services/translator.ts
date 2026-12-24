import type { Locale } from '@/stores/settingsShared'
import { localeLanguage } from '@/utils/locale'

// Translating the RDW's Dutch without a server of our own in between: by the browser's built-in
// translator where there is one (Chrome and Edge on a computer), on the device itself, and
// otherwise as a link to a translation site.

type Availability = 'unavailable' | 'downloadable' | 'downloading' | 'available'

interface Languages {
  sourceLanguage: string
  targetLanguage: string
}

interface BrowserTranslator {
  translate(text: string): Promise<string>
  destroy(): void
}

/** The part of the Translator API used here. */
export interface TranslatorFactory {
  availability(languages: Languages): Promise<Availability>
  create(languages: Languages): Promise<BrowserTranslator>
}

function factory(): TranslatorFactory | undefined {
  return (globalThis as unknown as { Translator?: TranslatorFactory }).Translator
}

function fromDutch(locale: Locale): Languages {
  return { sourceLanguage: 'nl', targetLanguage: localeLanguage(locale) }
}

/**
 * Whether this browser can translate Dutch itself. "available" can start at once; the other two
 * fetch the language first, which a browser only does in answer to a click.
 */
export async function dutchTranslation(locale: Locale): Promise<Availability> {
  try {
    return (await factory()?.availability(fromDutch(locale))) ?? 'unavailable'
  } catch {
    return 'unavailable'
  }
}

/** The texts in the interface language, by their Dutch original. Rejects when the browser cannot. */
export async function translateDutch(
  texts: readonly string[],
  locale: Locale,
): Promise<ReadonlyMap<string, string>> {
  const translator = await factory()?.create(fromDutch(locale))
  if (!translator) throw new Error('This browser has no translator')
  try {
    const translations = new Map<string, string>()
    // One at a time: the browser queues them anyway.
    for (const text of texts) translations.set(text, await translator.translate(text))
    return translations
  } finally {
    translator.destroy()
  }
}

/** Google Translate with the text filled in. It is sent there when the link is followed. */
export function translationLink(text: string, locale: Locale): string {
  return `https://translate.google.com/?sl=nl&tl=${locale}&op=translate&text=${encodeURIComponent(text)}`
}
