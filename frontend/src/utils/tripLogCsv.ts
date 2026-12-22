import type { TripLogEntry } from '@/services/tripLogApi'
import { csvFormatFor, toCsv, type CsvCell } from '@/utils/csv'
import { formatDate, formatTime, numberLocale } from '@/utils/format'
import {
  endLabel,
  loggedDistanceKm,
  periodKey,
  tripFuel,
  type TripLogPeriod,
} from '@/utils/tripLog'
import type { UnitFormatter } from '@/utils/units'
import type { VehicleType } from '@/services/vehicleApi'
import { energyUnit } from '@/utils/energy'
import type { VehicleDriver } from '@/services/driversApi'
import { driverName } from '@/utils/drivers'

// `t` is injected rather than obtained via useI18n() so this stays a plain, directly testable
// function, as in tripRows.
type Translate = (key: string, named?: Record<string, unknown>) => string

export interface TripLogCsvContext {
  t: Translate
  /** The distances are written in the unit the log is read in, and the headers say which. */
  units: UnitFormatter
  /** False when place names are switched off: the ends are then written as coordinates. */
  placesShown: boolean
  /** A plain hybrid's log gets a column for the fuel each trip burned. */
  vehicleType: VehicleType
  /** The car's drivers: a car with any gets a column for who drove, blank where nobody is known. */
  drivers?: readonly VehicleDriver[]
}

/**
 * The trip log as CSV, one trip per line, with the columns a Dutch "rittenregistratie" asks for:
 * date, where from and where to, the odometer at either end, the distance, and whether the trip
 * was business or private. Times and notes ride along; a trip nobody classified yet has a blank
 * purpose rather than a guess. A plain hybrid's log adds the fuel each trip burned, blank for a
 * trip the car sent no readings for. A car with drivers adds who drove.
 */
export function tripLogCsv(entries: readonly TripLogEntry[], ctx: TripLogCsvContext): string {
  const { t, units, placesShown, vehicleType, drivers = [] } = ctx
  const withFuel = energyUnit(vehicleType) === 'litres'
  const withDriver = drivers.length > 0
  const volume = (entry: TripLogEntry) => {
    const fuel = tripFuel(entry, vehicleType)
    return fuel === null ? null : Math.round(units.convert('volume', fuel.litres) * 100) / 100
  }
  // A number rather than text, so a spreadsheet can add the column up.
  const distance = (km: number | null) =>
    km === null ? null : Math.round(units.convert('distance', km) * 10) / 10
  const unit = { unit: units.symbol('distance') }

  const header: CsvCell[] = [
    t('tripLog.csv.date'),
    t('tripLog.csv.departed'),
    t('tripLog.csv.arrived'),
    t('tripLog.csv.from'),
    t('tripLog.csv.to'),
    t('tripLog.csv.odometerStart', unit),
    t('tripLog.csv.odometerEnd', unit),
    t('tripLog.csv.distance', unit),
    ...(withFuel ? [t('tripLog.csv.fuel', { unit: units.symbol('volume') })] : []),
    t('tripLog.csv.purpose'),
    ...(withDriver ? [t('tripLog.csv.driver')] : []),
    t('tripLog.csv.notes'),
  ]

  const rows = entries.map((entry): CsvCell[] => [
    formatDate(entry.startedAt),
    formatTime(entry.startedAt),
    formatTime(entry.endedAt),
    endLabel(placesShown ? entry.startPlace : null, entry.startLatitude, entry.startLongitude),
    endLabel(placesShown ? entry.endPlace : null, entry.endLatitude, entry.endLongitude),
    distance(entry.odometerStartKm),
    distance(entry.odometerEndKm),
    distance(loggedDistanceKm(entry)),
    ...(withFuel ? [volume(entry)] : []),
    entry.purpose ? t(`tripLog.purpose.${entry.purpose}`) : null,
    ...(withDriver ? [driverName(drivers, entry.driverId)] : []),
    entry.notes,
  ])

  return toCsv([header, ...rows], csvFormatFor(numberLocale()))
}

/** "trip-log-2026-09.csv": sorts by period in a folder, whatever the interface language. */
export function tripLogFileName(period: TripLogPeriod): string {
  return `trip-log-${periodKey(period)}.csv`
}
