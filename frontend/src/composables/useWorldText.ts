import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { useUiSettingsStore } from '@/stores/settingsUi'
import type { WorldFeat, WorldTown } from '@/services/worldApi'
import { useUnits } from '@/composables/useUnits'
import { formatDate, formatNumber } from '@/utils/format'
import { localDay } from '@/utils/dates'
import { localeTag } from '@/utils/locale'
import { badgeOf } from '@/utils/worldArt'

/** The words and figures on My world's badges and stamps, in the reader's language and units. */
export function useWorldText() {
  const { t } = useI18n()
  const units = useUnits()
  const settings = useUiSettingsStore()

  const grouped = (value: number) => formatNumber(value, 0, true)

  /** A day as the page writes it. */
  function day(date: string): string {
    return formatDate(localDay(date), { day: 'numeric', month: 'short', year: 'numeric' })
  }

  /** A day as a stamp has it: in capitals, without the points and little words between. */
  function stampDay(date: string | Date, year = true): string {
    const at = typeof date === 'string' ? localDay(date) : date
    return formatDate(at, {
      day: '2-digit',
      month: 'short',
      ...(year ? { year: 'numeric' } : {}),
    })
      .replace(/[.,]/g, '')
      .replace(/ de /g, ' ')
      .toLocaleUpperCase()
  }

  /** The figure or word on a badge's ribbon. */
  function ribbon(feat: WorldFeat): string {
    switch (feat.kind) {
      case 'areas':
        return grouped(feat.value ?? 0)
      case 'distance':
        return `${grouped(feat.value ?? 0)} ${units.value.symbol('distance')}`
      case 'longTrip':
        return `+${grouped(feat.value ?? 0)} ${units.value.symbol('distance')}`
      case 'highest':
        return units.value.format('elevation', feat.value, { decimals: 0, grouped: true }) ?? ''
      case 'coast':
        return `0 ${units.value.symbol('elevation')}`
      default:
        return t(`world.ribbon.${feat.kind}`, { n: feat.value ?? 0 })
    }
  }

  const badgeName = (feat: WorldFeat) => t(`world.badges.${badgeOf(feat)}.name`)

  /** What a badge was given for. */
  function badgeHow(feat: WorldFeat): string {
    const distance = `${grouped(feat.value ?? 0)} ${units.value.symbol('distance')}`
    return t(`world.badges.${badgeOf(feat)}.how`, {
      n: grouped(feat.value ?? 0),
      distance,
      height: units.value.format('elevation', feat.value, { decimals: 0, grouped: true }) ?? '',
    })
  }

  // The names of countries come with the browser, in the interface's language.
  const countries = computed(
    () => new Intl.DisplayNames([localeTag(settings.locale)], { type: 'region' }),
  )
  function country(code: string | null): string | null {
    if (!code || !/^[A-Z]{2}$/.test(code)) return null
    return countries.value.of(code) ?? null
  }

  /** Where a town is: its region and country, whichever are known. */
  function whereabouts(town: Pick<WorldTown, 'region' | 'countryCode' | 'name'>): string {
    const region = town.region === town.name ? null : town.region
    return [region, country(town.countryCode)].filter(Boolean).join(', ')
  }

  /** Badges for a distance come in kilometres and in miles: only those in the reader's unit. */
  const inMyUnits = (feat: WorldFeat) =>
    feat.unit === null || feat.unit === settings.effectiveUnits.distance

  return { day, stampDay, ribbon, badgeName, badgeHow, country, whereabouts, inMyUnits }
}
