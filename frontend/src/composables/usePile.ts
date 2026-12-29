import { computed, ref, type Ref } from 'vue'
import { PHONE_MEDIA_QUERY } from '@/utils/viewport'
import { useMediaQuery } from './useMediaQuery'

/** How many show before the pile: two rows on a phone, about as much of a wider screen. */
const FEW_ON_PHONE = 4
const FEW = 8

/**
 * The first few of a list and a pile of the others (WorldPile), until someone opens it, so a page
 * with several of them stays short. One left over is no pile: it shows with the rest.
 */
export function usePile<T>(items: Ref<readonly T[]>) {
  const phone = useMediaQuery(PHONE_MEDIA_QUERY)
  const open = ref(false)
  const few = computed(() => (phone.value ? FEW_ON_PHONE : FEW))
  const canPile = computed(() => items.value.length > few.value + 1)
  const shown = computed(() =>
    open.value || !canPile.value ? items.value : items.value.slice(0, few.value),
  )
  const piled = computed(() => items.value.slice(shown.value.length))
  return { open, canPile, shown, piled }
}
