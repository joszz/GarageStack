import {
  computed,
  inject,
  onScopeDispose,
  provide,
  ref,
  shallowReactive,
  shallowRef,
  watch,
  type InjectionKey,
  type Ref,
} from 'vue'
import { useErrorMessage } from '@/composables/useErrorMessage'

/** A setting that is typed or slid first and saved afterwards, together with the others. */
export interface SettingsDraft {
  changed: Readonly<Ref<boolean>>
  /** Saves what was changed. Throws when that is refused, and then keeps what was typed. */
  save: () => Promise<void>
  /** Puts back what is saved. */
  reset: () => void
}

interface SettingsDraftGroup {
  add: (draft: SettingsDraft) => void
  remove: (draft: SettingsDraft) => void
  busy: Readonly<Ref<boolean>>
}

const groupKey: InjectionKey<SettingsDraftGroup> = Symbol('settingsDrafts')

/**
 * One Save for every draft in the components below this one, so a page of settings does not have a
 * button for each. The drafts add themselves with `useSettingsDraft`.
 */
export function provideSettingsDrafts() {
  const errorMessage = useErrorMessage()
  const drafts = shallowReactive(new Set<SettingsDraft>())
  const busy = ref(false)
  const saved = ref(false)
  const failures = shallowRef<unknown[]>([])

  /** Why the last save was refused, a reason two drafts share given once. */
  const errors = computed(() => [
    ...new Set(failures.value.map(errorMessage).filter((message) => message !== null)),
  ])

  const changed = computed(() => [...drafts].some((draft) => draft.changed.value))

  /** Forgets how the last save went. */
  function clearResult() {
    saved.value = false
    failures.value = []
  }

  // Typed back to what was saved: there is nothing left for the error to be about.
  watch(changed, (now) => {
    if (!now && !busy.value) failures.value = []
  })

  // One after another, as they may write to the same vehicle. One that is refused does not keep
  // the others from being saved: it stays changed, with its reason.
  async function save() {
    if (busy.value || !changed.value) return
    clearResult()
    busy.value = true
    const refused: unknown[] = []
    for (const draft of drafts) {
      if (!draft.changed.value) continue
      try {
        await draft.save()
      } catch (e) {
        refused.push(e)
      }
    }
    failures.value = refused
    saved.value = refused.length === 0
    busy.value = false
  }

  function reset() {
    clearResult()
    for (const draft of drafts) draft.reset()
  }

  provide(groupKey, {
    add: (draft) => drafts.add(draft),
    remove: (draft) => drafts.delete(draft),
    busy,
  })

  return { changed, busy, saved, errors, save, reset, clearResult }
}

/** Adds a draft to the Save around it, for as long as its component is there. */
export function useSettingsDraft(draft: SettingsDraft): { busy: Readonly<Ref<boolean>> } {
  const group = inject(groupKey)
  if (!group) throw new Error('useSettingsDraft needs provideSettingsDrafts in a parent')
  group.add(draft)
  onScopeDispose(() => group.remove(draft))
  return { busy: group.busy }
}
