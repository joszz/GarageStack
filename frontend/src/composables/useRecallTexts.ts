import { computed, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRegistration } from '@/composables/useRegistration'
import type { RdwRecall } from '@/services/rdwApi'
import { translationLink } from '@/services/translator'
import { useRecallTextStore } from '@/stores/recallTexts'
import type { Locale } from '@/stores/settingsShared'

/** A recall text as it shows: what language it is in is only said when it is not the interface's. */
export interface RecallText {
  text: string
  lang?: 'nl'
}

/** The active car's recall texts, in the interface language as far as that can be had. */
export function useRecallTexts() {
  const { locale } = useI18n()
  const { known } = useRegistration()
  const store = useRecallTextStore()

  const texts = computed(() => [
    ...new Set(
      (known.value?.recalls ?? [])
        .flatMap((recall) => [recall.defect, recall.risk, recall.repair])
        .filter((text) => text !== null),
    ),
  ])
  watch([texts, locale], () => void store.prepare(texts.value, locale.value as Locale), {
    immediate: true,
  })

  /** Whether the interface is in the RDW's own language, with nothing to translate. */
  const dutch = computed(() => locale.value === 'nl')

  function inDutch(text: string): RecallText {
    return dutch.value ? { text } : { text, lang: 'nl' }
  }

  /** The text translated, or in Dutch while it is not. */
  function show(text: string): RecallText {
    const translated = store.translations.get(text)
    return translated === undefined ? inDutch(text) : { text: translated }
  }

  /** Where to read the whole recall in the interface language, for a browser that cannot do it. */
  function linkFor(recall: RdwRecall): string {
    const text = [recall.defect, recall.risk, recall.repair].filter(Boolean).join('\n\n')
    return translationLink(text, locale.value as Locale)
  }

  return {
    dutch,
    status: computed(() => store.status),
    translate: store.translate,
    show,
    inDutch,
    linkFor,
  }
}
