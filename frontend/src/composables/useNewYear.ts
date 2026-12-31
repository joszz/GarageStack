import { computed } from 'vue'
import { newYearAt } from '@/utils/newYear'
import { useNow } from './useNow'

/** Where the calendar stands towards the turn of the year. Twice a second, so no second is skipped. */
export function useNewYear() {
  const now = useNow(500)
  return computed(() => newYearAt(new Date(now.value)))
}
