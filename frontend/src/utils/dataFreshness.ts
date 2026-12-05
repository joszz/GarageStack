import type { TelemetrySnapshot } from '@/services/vehicleApi'

/**
 * Past one of the gateway's daily polls of a sleeping car, so a report should have come by now.
 */
export const AGING_AFTER_HOURS = 24

/** The default of the API's STALE_DATA_HOURS, after which the "No data from the car" alert goes out. */
export const STALE_AFTER_HOURS = 48

/** How old the car's newest report is: in time, past a daily poll, or past the stale-data alert. */
export type DataFreshness = 'fresh' | 'aging' | 'stale'

const HOUR_MS = 3_600_000

type ReportStamps = Pick<
  TelemetrySnapshot,
  'recordedAt' | 'lastVehicleStateAt' | 'lastChargeStateAt'
>

/**
 * When the car last reported, by the gateway's stamps on its polls, as the API's stale-data alert
 * reads it (NewestReportAt): a message the broker replays on reconnect keeps its old stamp, so it
 * does not pass for a new report the way the time its row was written would.
 */
export function lastReportAt(status: ReportStamps): Date {
  const stamps = [status.lastVehicleStateAt, status.lastChargeStateAt]
    .filter((at): at is string => at !== null)
    .map((at) => new Date(at).getTime())
  return new Date(stamps.length > 0 ? Math.max(...stamps) : status.recordedAt)
}

export function dataFreshness(reportedAt: Date, now: number): DataFreshness {
  const hours = (now - reportedAt.getTime()) / HOUR_MS
  if (hours >= STALE_AFTER_HOURS) return 'stale'
  if (hours >= AGING_AFTER_HOURS) return 'aging'
  return 'fresh'
}
