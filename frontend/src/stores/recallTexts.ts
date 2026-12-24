import { defineStore } from 'pinia'
import { ref, shallowRef } from 'vue'
import { dutchTranslation, translateDutch } from '@/services/translator'
import type { Locale } from '@/stores/settingsShared'

/**
 * How far the recall texts are towards the interface language:
 * - `original`: Dutch, and this browser cannot translate it
 * - `offered`: Dutch, and this browser can once it is asked to
 * - `translating` and `translated` by the browser
 */
export type RecallTextStatus = 'original' | 'offered' | 'translating' | 'translated'

interface Job {
  texts: readonly string[]
  locale: Locale
}

const NONE: ReadonlyMap<string, string> = new Map()

/**
 * The RDW's recall texts in the interface language, shared by everything that shows a recall. The
 * RDW writes them in Dutch only, and the browser translates them where it can.
 */
export const useRecallTextStore = defineStore('recallTexts', () => {
  const status = ref<RecallTextStatus>('original')
  /** By the Dutch text. */
  const translations = shallowRef(NONE)
  let job: Job | null = null

  /** Translates the texts right away where that takes no download, and offers to where it does. */
  async function prepare(texts: readonly string[], locale: Locale) {
    if (job?.locale === locale && job.texts.join('\n') === texts.join('\n')) return
    const mine: Job = { texts, locale }
    job = mine
    status.value = 'original'
    translations.value = NONE
    if (locale === 'nl' || texts.length === 0) return

    const availability = await dutchTranslation(locale)
    if (job !== mine) return
    if (availability === 'available') await run(mine)
    else if (availability !== 'unavailable') status.value = 'offered'
  }

  /** What was offered, from a click. */
  async function translate() {
    if (job && status.value === 'offered') await run(job)
  }

  async function run(mine: Job) {
    status.value = 'translating'
    try {
      const result = await translateDutch(mine.texts, mine.locale)
      if (job !== mine) return
      translations.value = result
      status.value = 'translated'
    } catch (error) {
      console.warn('[rdw] the browser could not translate the recall texts', error)
      if (job === mine) status.value = 'original'
    }
  }

  return { status, translations, prepare, translate }
})
