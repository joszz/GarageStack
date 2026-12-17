import type { TelemetrySnapshot, Trip, TripPoint } from '@/services/vehicleApi'

/**
 * The most positions a live trail keeps. A car reports about twice a minute, so this is hours of
 * driving; a longer trip loses its oldest live positions, which the trip itself has by then.
 */
export const MAX_LIVE_POSITIONS = 500

type TrailTelemetry = Pick<
  TelemetrySnapshot,
  'recordedAt' | 'latitude' | 'longitude' | 'speed' | 'currentJourneyDistance'
>

/**
 * The positions the car reported on the trip it is driving, with the newest reading added: a new
 * position goes on the end, the same one again changes nothing, and a car that has parked or
 * reports no position starts the trail afresh.
 */
export function followTrail(
  trail: readonly TripPoint[],
  status: TrailTelemetry | null,
): readonly TripPoint[] {
  const { latitude, longitude } = status ?? {}
  if (
    !status ||
    !(status.currentJourneyDistance && status.currentJourneyDistance > 0) ||
    typeof latitude !== 'number' ||
    typeof longitude !== 'number'
  ) {
    return trail.length === 0 ? trail : []
  }
  const last = trail[trail.length - 1]
  if (last && last.latitude === latitude && last.longitude === longitude) return trail
  const point: TripPoint = {
    recordedAt: status.recordedAt,
    latitude,
    longitude,
    speed: status.speed,
  }
  return [...trail.slice(-(MAX_LIVE_POSITIONS - 1)), point]
}

/**
 * The trip being driven as far as the car has got: its fixes as fetched, then the live positions
 * reported after the last of them. The same trip when there are none, so a view drawing it is not
 * redrawn for nothing.
 */
export function withLivePositions(trip: Trip, trail: readonly TripPoint[]): Trip {
  const lastFix = trip.points[trip.points.length - 1]
  const since = lastFix ? Date.parse(lastFix.recordedAt) : Number.NEGATIVE_INFINITY
  const newer = trail.filter((point) => Date.parse(point.recordedAt) > since)
  return newer.length === 0 ? trip : { ...trip, points: [...trip.points, ...newer] }
}
