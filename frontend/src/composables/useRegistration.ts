import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import type { RdwRecall } from '@/services/rdwApi'
import { useRdwStore } from '@/stores/rdw'
import { formatDate } from '@/utils/format'
import { formatPlate } from '@/utils/licensePlate'
import { parseLocalDate } from '@/utils/period'

export type RegistrationVariant = 'success' | 'warning' | 'danger'

/** An APK within this many days wants an appointment. */
const APK_SOON_DAYS = 30

/** The RDW's ratings that have a name; it may add others. */
const SEVERITIES = ['ERN', 'GEM', 'NNB']

/**
 * The active car's Dutch registration as the RDW has it, put into words: the APK, the insurance and
 * the recalls. Shared by the dashboard card, the planner's panel and the dialog behind both. It reads
 * the store only; whoever shows it loads it.
 */
export function useRegistration() {
  const { t } = useI18n()
  const store = useRdwStore()

  // Written as on the car: HPK-98-B.
  const plate = computed(() =>
    store.status?.licensePlate ? formatPlate(store.status.licensePlate) : null,
  )
  const info = computed(() => store.status?.info ?? null)
  const known = computed(() => (info.value?.found ? info.value : null))
  const openRecalls = computed(() => known.value?.recalls.filter((r) => r.open) ?? [])
  const repairedRecalls = computed(() => known.value?.recalls.filter((r) => !r.open) ?? [])
  const daysLeft = computed(() => known.value?.apkDaysLeft ?? null)

  const value = computed(() => {
    if (!info.value) return t('rdw.notLookedUp')
    if (!info.value.found) return t('rdw.plateUnknown')
    const days = daysLeft.value
    if (days === null) return '-'
    if (days < 0) return t('rdw.expired')
    if (days === 0) return t('rdw.lastDay')
    return t('rdw.daysLeft', { n: days }, days)
  })

  const note = computed(() => {
    if (!known.value) return plate.value ? t('rdw.plate', { plate: plate.value }) : undefined
    return t('rdw.openRecalls', { n: openRecalls.value.length }, openRecalls.value.length)
  })

  // Red for what keeps the car off the road (no APK, no insurance), amber for what wants an
  // appointment soon (an APK within the month, a recall to have repaired).
  const apkVariant = computed((): RegistrationVariant | undefined => {
    const days = daysLeft.value
    if (days === null) return undefined
    if (days < 0) return 'danger'
    return days <= APK_SOON_DAYS ? 'warning' : 'success'
  })

  const variant = computed((): RegistrationVariant | undefined => {
    if (!known.value) return undefined
    if (apkVariant.value === 'danger' || known.value.wamInsured === false) return 'danger'
    if (apkVariant.value === 'warning' || openRecalls.value.length > 0) return 'warning'
    return 'success'
  })

  const apkDate = computed(() => {
    const date = parseLocalDate(known.value?.apkExpiresOn)
    return date ? formatDate(date, { day: 'numeric', month: 'long', year: 'numeric' }) : null
  })

  const apkDaysText = computed(() => {
    const days = daysLeft.value
    if (days === null) return null
    return days < 0
      ? t('rdw.apkExpiredOn', { n: -days }, -days)
      : t('rdw.apkDaysLeft', { n: days }, days)
  })

  const insurance = computed(() => {
    const insured = known.value?.wamInsured
    if (insured === true) return t('rdw.insured')
    if (insured === false) return t('rdw.notInsured')
    return t('rdw.insuranceUnknown')
  })

  // The RDW's trade name often starts with the make already ("MG EHS PLUG-IN HYBRID").
  const vehicleName = computed(() => {
    const make = known.value?.make ?? ''
    const model = known.value?.model ?? ''
    if (!model) return make
    return model.toUpperCase().startsWith(make.toUpperCase()) ? model : `${make} ${model}`.trim()
  })

  function severityLabel(recall: RdwRecall): string | null {
    return recall.severity && SEVERITIES.includes(recall.severity)
      ? t(`rdw.severity.${recall.severity}`)
      : null
  }

  return {
    plate,
    info,
    known,
    openRecalls,
    repairedRecalls,
    daysLeft,
    value,
    note,
    apkVariant,
    variant,
    apkDate,
    apkDaysText,
    insurance,
    vehicleName,
    severityLabel,
  }
}
