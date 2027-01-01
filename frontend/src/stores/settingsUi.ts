import { defineStore } from 'pinia'
import { computed, reactive, ref, toRefs, watch } from 'vue'
import type { CarColors, CarModelId, Theme, Locale, VehicleTypeOverride } from './settingsShared'
import {
  osPreferredTheme,
  browserLocale,
  CAR_COLOR_SCHEMES,
  CUSTOM_CAR_COLOR_SCHEME,
  DEFAULT_CAR_COLOR_SCHEME,
  loadStoredSettings,
  CAR_MODEL_IDS,
  DEFAULT_CAR_MODEL,
  parseCarColorChoice,
  parseHexColor,
  persistSettings,
  resolveCarColors,
} from './settingsShared'
import { setRegionalFormat } from '@/utils/format'
import { isCurrency, regionCurrency, type Currency } from '@/utils/currency'
import {
  DEFAULT_HAPTIC_LEVEL,
  HAPTIC_LEVELS,
  setHapticLevel,
  type HapticLevel,
} from '@/utils/haptics'
import { applyTheme } from '@/utils/theme'
import { BUILT_IN_CHOICES, THEME_ID } from '@/themes/format'
import { useThemesStore } from './themes'
import {
  CHARGE_HISTORY_PERIOD,
  MAP_PERIOD,
  parsePeriod,
  presetPeriod,
  STATS_PERIOD,
  type Period,
  type PeriodOptions,
  type PeriodPreset,
} from '@/utils/period'
import { parseTripLogPeriod, type TripLogPeriod } from '@/utils/tripLog'
import { AVATAR_COLOR_SETTINGS, type AvatarColorSetting } from '@/utils/avatar'
import {
  DEFAULT_LOG_LEVEL,
  LOG_LEVEL_CHOICES,
  LOG_SOURCE_CHOICES,
  type LogLevel,
  type LogSourceChoice,
} from '@/services/logsApi'
import {
  detectRegion,
  isRegion,
  regionHourCycle,
  type HourCycle,
  type Region,
} from '@/utils/region'
import {
  AUTO_UNITS,
  DISTANCE_UNITS,
  ENERGY_CONSUMPTION_UNITS,
  FUEL_CONSUMPTION_UNITS,
  PRESSURE_UNITS,
  resolveUnits,
  TEMPERATURE_UNITS,
  type UnitSettings,
} from '@/utils/units'

export type {
  Theme,
  Locale,
  VehicleTypeOverride,
  CarColors,
  CarColorScheme,
} from './settingsShared'
export { CAR_COLOR_SCHEMES, CUSTOM_CAR_COLOR_SCHEME }

/** The region dates, the clock and "auto" units follow: the detected one, or one chosen instead. */
export type RegionSetting = 'auto' | Region
export type ClockSetting = 'auto' | HourCycle

export const CLOCK_SETTINGS: readonly ClockSetting[] = ['auto', 'h23', 'h12']

/** The currency costs show in, or "auto" for the one the region pays in. */
export type CurrencySetting = 'auto' | Currency

/**
 * How a phone gets around: the menu button in the top bar, or a bar along the bottom of the
 * screen with the main pages and More. A larger screen has the menu beside the page either way.
 */
export type PhoneNavigation = 'menu' | 'bar'

export const PHONE_NAVIGATIONS: readonly PhoneNavigation[] = ['menu', 'bar']

const STORAGE_KEY = 'garagestack-settings-ui'

/**
 * The browser settings that belong to one car rather than to the whole account. Only how it is
 * drawn: the type override describes the car, so it is kept with the car on the server.
 */
export interface VehicleUiSettings {
  carColorScheme: string
  /** The car's own custom paints; without them it shares the account-wide pair. */
  carCustomColors?: CarColors | null
  /** The car's own drawing; without one it shares the account-wide one. */
  carModel?: CarModelId
}

interface UiSettings {
  /** 'light', 'dark', 'system' for whichever the device prefers, or the id of a colour theme. */
  theme: string
  /**
   * Whether a theme's effect moves; null leaves it to the device, which may ask for less motion.
   * This device only.
   */
  themeEffects: boolean | null
  locale: Locale
  showCardInfoIcons: boolean
  phoneNavigation: PhoneNavigation
  placeNamesEnabled: boolean
  colorfulMaps: boolean
  /** Whether the installed app keeps the screen on while it is in view. This device only. */
  keepScreenOn: boolean
  /** Whether the installed app records the phone's GPS for the car's trips. This device only. */
  recordPhoneGps: boolean
  /** How strongly the phone vibrates, or not at all (utils/haptics). This device only. */
  hapticLevel: HapticLevel
  carColorScheme: string
  /** The paints of the custom scheme, null until it is first chosen. */
  carCustomColors: CarColors | null
  /** Which car is drawn (assets/cars). */
  carModel: CarModelId
  vehicleTypeOverride: VehicleTypeOverride
  /** Each page's own period, of the presets it offers (utils/period). */
  mapPeriod: Period
  statsPeriod: Period
  /** The trip log's month or year; null follows the calendar to the current month. */
  tripLogPeriod: TripLogPeriod | null
  /** Whether the trip log lists the hidden trips too. */
  tripLogShowHidden: boolean
  /** Whether the trip log lists only the starred trips. */
  tripLogOnlyFavourites: boolean
  /**
   * The favourite route whose runs the trip log lists, and the one the map draws, by id; null lists
   * every trip. An id the car has no route for (another car's) filters nothing.
   */
  tripLogRouteId: number | null
  mapRouteId: number | null
  chargeHistoryPeriod: Period
  /** The log viewer's files and the lowest level it shows. */
  logSource: LogSourceChoice
  logLevel: LogLevel
  notificationTypeExclusions: string[]
  /** The opt-in notification types this device switched on (the weekly and monthly summaries). */
  notificationTypeInclusions: string[]
  /**
   * The notification types this device switched off for one car only, by vehicle id. They come on
   * top of notificationTypeExclusions, which leave a type out for every car.
   */
  notificationTypeExclusionsByVehicle: Record<string, string[]>
  /**
   * The colour and the drawing of each car, by VIN, used only while the account has more than one
   * car. A car without an entry, and every one-car install, uses the ones above. vehicleTypeOverride
   * above is from before the type moved to the car's own settings, and only counts with one car.
   */
  vehicleSettings: Record<string, VehicleUiSettings>
  region: RegionSetting
  clock: ClockSetting
  units: UnitSettings
  currency: CurrencySetting
  /** The colour of the account's avatar in the menu, or "auto" for the one its name gives. */
  avatarColor: AvatarColorSetting
  /** The user's own avatar colour, null until it is first picked. */
  avatarCustomColor: string | null
}

function defaultsFor(): UiSettings {
  return {
    theme: 'system',
    themeEffects: null,
    locale: browserLocale(),
    showCardInfoIcons: true,
    phoneNavigation: 'menu',
    placeNamesEnabled: true,
    colorfulMaps: false,
    keepScreenOn: false,
    recordPhoneGps: false,
    hapticLevel: DEFAULT_HAPTIC_LEVEL,
    carColorScheme: DEFAULT_CAR_COLOR_SCHEME,
    carCustomColors: null,
    carModel: DEFAULT_CAR_MODEL,
    vehicleTypeOverride: 'auto',
    mapPeriod: { ...MAP_PERIOD.fallback },
    statsPeriod: { ...STATS_PERIOD.fallback },
    tripLogPeriod: null,
    tripLogShowHidden: false,
    tripLogOnlyFavourites: false,
    tripLogRouteId: null,
    mapRouteId: null,
    chargeHistoryPeriod: { ...CHARGE_HISTORY_PERIOD.fallback },
    logSource: 'all',
    logLevel: DEFAULT_LOG_LEVEL,
    notificationTypeExclusions: [],
    notificationTypeInclusions: [],
    notificationTypeExclusionsByVehicle: {},
    vehicleSettings: {},
    // Everything follows the region the browser is in, which its time zone tells far better than
    // its language does. An install from before these settings keeps the units it stored.
    region: 'auto',
    clock: 'auto',
    units: { ...AUTO_UNITS },
    currency: 'auto',
    avatarColor: 'auto',
    avatarCustomColor: null,
  }
}

const LOCALES: readonly Locale[] = ['en', 'nl', 'es', 'fr', 'pt', 'pt-PT']
const VEHICLE_TYPE_OVERRIDES: readonly VehicleTypeOverride[] = ['auto', 'hev', 'phev', 'bev']
// localStorage is user-editable and survives old builds, and the account's copy may have been
// saved by an older or newer build on another device: an unknown value would otherwise be applied
// verbatim (an unstyled theme, a select with no matching option).
function oneOf<T>(value: unknown, allowed: readonly T[], fallback: T): T {
  return (allowed as readonly unknown[]).includes(value) ? (value as T) : fallback
}

// A page's period, or the one an older build kept as a number of days: the days in `carried` come
// back as the preset of the same name, so nobody finds a page on another period than they left it.
const DAYS_PRESETS: Record<number, Exclude<PeriodPreset, 'custom'>> = {
  7: 'last7',
  30: 'last30',
  90: 'last90',
}

// A route filter as saved: a route's id, or null for none.
function parseRouteId(raw: unknown): number | null {
  return typeof raw === 'number' && Number.isInteger(raw) && raw > 0 ? raw : null
}

function parsePagePeriod(
  raw: unknown,
  storedDays: unknown,
  options: PeriodOptions,
  carried: readonly number[],
): Period {
  const period = parsePeriod(raw, options.presets)
  if (period) return period
  const days = storedDays as number
  return carried.includes(days) ? presetPeriod(DAYS_PRESETS[days]!) : { ...options.fallback }
}

function orAuto<T>(allowed: readonly T[]): readonly ('auto' | T)[] {
  return ['auto', ...allowed]
}

// Each unit is checked on its own, so one unknown value (a unit an older build offered, say)
// falls back alone instead of resetting the others.
function parseUnits(raw: unknown, fallback: UnitSettings): UnitSettings {
  const units = typeof raw === 'object' && raw !== null ? (raw as Record<string, unknown>) : {}
  return {
    distance: oneOf(units.distance, orAuto(DISTANCE_UNITS), fallback.distance),
    temperature: oneOf(units.temperature, orAuto(TEMPERATURE_UNITS), fallback.temperature),
    pressure: oneOf(units.pressure, orAuto(PRESSURE_UNITS), fallback.pressure),
    fuelConsumption: oneOf(
      units.fuelConsumption,
      orAuto(FUEL_CONSUMPTION_UNITS),
      fallback.fuelConsumption,
    ),
    energyConsumption: oneOf(
      units.energyConsumption,
      orAuto(ENERGY_CONSUMPTION_UNITS),
      fallback.energyConsumption,
    ),
  }
}

// An account holds a handful of cars at most; the cap only keeps a hand-edited copy from
// growing without bound.
const MAX_VEHICLE_SETTINGS = 50
const MAX_VIN_LENGTH = 32

// Each car's entry is checked on its own, and each of its values falls back to the account-wide
// one, so one bad value never resets another car.
function parseVehicleSettings(
  raw: unknown,
  fallback: Pick<UiSettings, 'carColorScheme'>,
): Record<string, VehicleUiSettings> {
  if (typeof raw !== 'object' || raw === null || Array.isArray(raw)) return {}
  const result: Record<string, VehicleUiSettings> = {}
  for (const [vin, value] of Object.entries(raw).slice(0, MAX_VEHICLE_SETTINGS)) {
    if (!vin || vin.length > MAX_VIN_LENGTH) continue
    if (typeof value !== 'object' || value === null) continue
    const entry = value as Record<string, unknown>
    result[vin] = parseCarColorChoice(
      entry.carColorScheme,
      entry.carCustomColors,
      fallback.carColorScheme,
    )
    const carModel = CAR_MODEL_IDS.find((id) => id === entry.carModel)
    if (carModel) result[vin].carModel = carModel
  }
  return result
}

// The cars are the account's, so the cap is the one above; a key that is not a vehicle id, or a
// car with no type switched off, is dropped rather than kept.
function parseVehicleNotificationExclusions(raw: unknown): Record<string, string[]> {
  if (typeof raw !== 'object' || raw === null || Array.isArray(raw)) return {}
  const result: Record<string, string[]> = {}
  for (const [vehicleId, value] of Object.entries(raw).slice(0, MAX_VEHICLE_SETTINGS)) {
    if (!/^[1-9]\d{0,8}$/.test(vehicleId) || !Array.isArray(value)) continue
    const types = [
      ...new Set((value as unknown[]).filter((v): v is string => typeof v === 'string')),
    ]
    if (types.length > 0) result[vehicleId] = types
  }
  return result
}

function parseRegion(raw: unknown, fallback: RegionSetting): RegionSetting {
  return raw === 'auto' || isRegion(raw) ? raw : fallback
}

function parseUiFields(parsed: Record<string, unknown>, fallback: UiSettings): UiSettings {
  const carColor = parseCarColorChoice(
    parsed.carColorScheme,
    parsed.carCustomColors,
    fallback.carColorScheme,
  )
  return {
    // Any id that could be a theme's: one that is not there (yet) shows as the device's own.
    theme:
      typeof parsed.theme === 'string' && THEME_ID.test(parsed.theme)
        ? parsed.theme
        : fallback.theme,
    themeEffects: typeof parsed.themeEffects === 'boolean' ? parsed.themeEffects : null,
    locale: oneOf(parsed.locale, LOCALES, fallback.locale),
    showCardInfoIcons: parsed.showCardInfoIcons !== false,
    phoneNavigation: oneOf(parsed.phoneNavigation, PHONE_NAVIGATIONS, fallback.phoneNavigation),
    // On unless explicitly turned off, so an install from before this setting existed keeps
    // the behaviour it already had.
    placeNamesEnabled: parsed.placeNamesEnabled !== false,
    colorfulMaps: parsed.colorfulMaps === true,
    keepScreenOn: parsed.keepScreenOn === true,
    recordPhoneGps: parsed.recordPhoneGps === true,
    hapticLevel: oneOf(parsed.hapticLevel, HAPTIC_LEVELS, fallback.hapticLevel),
    ...carColor,
    carModel: oneOf(parsed.carModel, CAR_MODEL_IDS, fallback.carModel),
    vehicleTypeOverride: oneOf(
      parsed.vehicleTypeOverride,
      VEHICLE_TYPE_OVERRIDES,
      fallback.vehicleTypeOverride,
    ),
    // The map's old default of 7 days is not carried, since nobody chose it: the map starts on
    // 30 days now, as the statistics do.
    mapPeriod: parsePagePeriod(parsed.mapPeriod, parsed.filterDays, MAP_PERIOD, [30, 90]),
    // The statistics shared the map's days until they had a period of their own.
    statsPeriod: parsePagePeriod(parsed.statsPeriod, parsed.filterDays, STATS_PERIOD, [7, 30, 90]),
    tripLogPeriod: parseTripLogPeriod(parsed.tripLogPeriod),
    tripLogShowHidden: parsed.tripLogShowHidden === true,
    tripLogOnlyFavourites: parsed.tripLogOnlyFavourites === true,
    tripLogRouteId: parseRouteId(parsed.tripLogRouteId),
    mapRouteId: parseRouteId(parsed.mapRouteId),
    // The old 365 days has no preset of its own, so it falls back to the 90 days it started on.
    chargeHistoryPeriod: parsePagePeriod(
      parsed.chargeHistoryPeriod,
      parsed.chargeHistoryDays,
      CHARGE_HISTORY_PERIOD,
      [30, 90],
    ),
    logSource: oneOf(parsed.logSource, LOG_SOURCE_CHOICES, fallback.logSource),
    logLevel: oneOf(parsed.logLevel, LOG_LEVEL_CHOICES, fallback.logLevel),
    notificationTypeExclusions: Array.isArray(parsed.notificationTypeExclusions)
      ? (parsed.notificationTypeExclusions as string[])
      : fallback.notificationTypeExclusions,
    notificationTypeInclusions: Array.isArray(parsed.notificationTypeInclusions)
      ? (parsed.notificationTypeInclusions as unknown[]).filter(
          (value): value is string => typeof value === 'string',
        )
      : fallback.notificationTypeInclusions,
    notificationTypeExclusionsByVehicle: parseVehicleNotificationExclusions(
      parsed.notificationTypeExclusionsByVehicle,
    ),
    vehicleSettings: parseVehicleSettings(parsed.vehicleSettings, carColor),
    region: parseRegion(parsed.region, fallback.region),
    clock: oneOf(parsed.clock, CLOCK_SETTINGS, fallback.clock),
    units: parseUnits(parsed.units, fallback.units),
    currency:
      parsed.currency === 'auto' || isCurrency(parsed.currency)
        ? parsed.currency
        : fallback.currency,
    avatarColor: oneOf(parsed.avatarColor, AVATAR_COLOR_SETTINGS, fallback.avatarColor),
    avatarCustomColor: parseHexColor(parsed.avatarCustomColor),
  }
}

function loadUiSettings(): UiSettings {
  const fallback = defaultsFor()
  return loadStoredSettings(
    STORAGE_KEY,
    (stored) => parseUiFields(stored, fallback),
    () => fallback,
  )
}

function applyCarColors({ primary, secondary }: CarColors) {
  document.documentElement.style.setProperty('--car-primary', primary)
  document.documentElement.style.setProperty('--car-secondary', secondary)
}

export const useUiSettingsStore = defineStore('settingsUi', () => {
  const settings = reactive(loadUiSettings())
  const detected = detectRegion()
  persistSettings({
    storageKey: STORAGE_KEY,
    section: 'ui',
    state: settings,
    parse: (raw) => parseUiFields(raw, defaultsFor()),
    // The notification checklist decides whether this browser is subscribed to push
    // (useNotificationPushSync), so it stays with the device: unticking everything on one
    // computer must not unsubscribe a phone, or subscribe it without a tap there. Keeping the
    // screen on suits a phone in a holder, not every computer the account signs in on, and only
    // the phone that travels in the car should record GPS. Every phone's motor feels different, so
    // the vibration is set by feel on each. Whether a theme may move depends on how strong the
    // device is and on what it asks for.
    localKeys: [
      'notificationTypeExclusions',
      'notificationTypeInclusions',
      'notificationTypeExclusionsByVehicle',
      'keepScreenOn',
      'recordPhoneGps',
      'hapticLevel',
      'themeEffects',
    ],
  })

  // Vibrating is a plain function too. At once, so a level just picked can be felt right away.
  watch(() => settings.hapticLevel, setHapticLevel, { immediate: true, flush: 'sync' })

  // What this device prefers, kept current: "system" follows it when the OS switches at sunset.
  const osTheme = ref<Theme>(osPreferredTheme())
  const osQuery = window.matchMedia('(prefers-color-scheme: light)')
  osQuery.addEventListener?.('change', () => (osTheme.value = osPreferredTheme()))

  /** The colour theme chosen, or null for a plain light or dark page. */
  const themes = useThemesStore()
  const colorTheme = computed(() => themes.find(settings.theme))
  // One that does not ship with the app: this installation's own, which has to be asked for.
  watch(
    () => settings.theme,
    (id) => {
      if (!BUILT_IN_CHOICES.includes(id) && !themes.isBundled(id)) void themes.load()
    },
    { immediate: true },
  )

  /** Whether the page is dark or light: the setting, with "system" resolved on this device. */
  const effectiveTheme = computed<Theme>(() => {
    if (colorTheme.value) return colorTheme.value.base
    return settings.theme === 'dark' || settings.theme === 'light' ? settings.theme : osTheme.value
  })

  const motionQuery = window.matchMedia('(prefers-reduced-motion: reduce)')
  const reducedMotion = ref(motionQuery.matches)
  motionQuery.addEventListener?.('change', () => (reducedMotion.value = motionQuery.matches))
  /** Whether a theme's effect moves here: as chosen on this device, or as the device asks. */
  const themeMoves = computed(() => settings.themeEffects ?? !reducedMotion.value)

  // The theme and the car's colours live on the document, so they follow the setting at once.
  watch([effectiveTheme, colorTheme], ([base, custom]) => applyTheme(base, custom), {
    immediate: true,
  })

  // The car whose own colour and drawing apply, set by the vehicle store: the active car once the
  // account has more than one. Null with a single car, or before the vehicle list is in, and then
  // the account-wide ones stand, as they did before there was a choice of car.
  const colorVin = ref<string | null>(null)
  function setColorVin(vin: string | null) {
    colorVin.value = vin
  }

  // Read and written for that car: its own entry when it has one, otherwise the account-wide
  // value. The first change made for a car gives it its own entry.
  function perVehicle<K extends keyof VehicleUiSettings>(key: K) {
    return computed<UiSettings[K]>({
      get: () => {
        const vin = colorVin.value
        const own: VehicleUiSettings[K] | undefined = vin
          ? settings.vehicleSettings[vin]?.[key]
          : undefined
        return (own || settings[key]) as UiSettings[K]
      },
      set: (value) => {
        const vin = colorVin.value
        if (!vin) {
          ;(settings as Pick<UiSettings, K>)[key] = value
          return
        }
        const current = settings.vehicleSettings[vin] ?? {
          carColorScheme: settings.carColorScheme,
          carCustomColors: settings.carCustomColors,
        }
        // Replaced whole, so the account sync sees the section change.
        settings.vehicleSettings = {
          ...settings.vehicleSettings,
          [vin]: { ...current, [key]: value },
        }
      },
    })
  }
  const carColorScheme = perVehicle('carColorScheme')
  const carCustomColors = perVehicle('carCustomColors')
  const carModel = perVehicle('carModel')

  /** The paints the car is drawn in now, whichever scheme they come from. */
  const carColors = computed(() => resolveCarColors(carColorScheme.value, carCustomColors.value))
  watch(carColors, applyCarColors, { immediate: true })

  /**
   * Picks a scheme. Custom chosen for the first time starts from the paints on screen, so the
   * colour pickers open on the car as it looks rather than on black.
   */
  function chooseCarColorScheme(id: string) {
    if (id === CUSTOM_CAR_COLOR_SCHEME && !carCustomColors.value) {
      carCustomColors.value = carColors.value
    }
    carColorScheme.value = id
  }

  // Detected once per page load: what this device says, so "auto" can differ between devices
  // while every choice made instead follows the account.
  const detectedRegion = computed(() => detected)
  const effectiveRegion = computed(() => (settings.region === 'auto' ? detected : settings.region))
  const effectiveHourCycle = computed(() =>
    settings.clock === 'auto' ? regionHourCycle(effectiveRegion.value) : settings.clock,
  )
  const effectiveUnits = computed(() => resolveUnits(settings.units, effectiveRegion.value))
  const effectiveCurrency = computed(() =>
    settings.currency === 'auto' ? regionCurrency(effectiveRegion.value) : settings.currency,
  )

  // Dates and times are written by plain functions (utils/format), which follow this at once.
  watch(
    [effectiveRegion, effectiveHourCycle],
    ([region, hourCycle]) => setRegionalFormat({ region, hourCycle }),
    { immediate: true },
  )

  return {
    ...toRefs(settings),
    // After the spread, so they stand in for the account-wide values of the same name.
    carColorScheme,
    carCustomColors,
    carModel,
    carColors,
    chooseCarColorScheme,
    setColorVin,
    effectiveTheme,
    colorTheme,
    themeMoves,
    detectedRegion,
    effectiveRegion,
    effectiveHourCycle,
    effectiveUnits,
    effectiveCurrency,
  }
})
