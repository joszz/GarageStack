import { onBeforeUnmount, ref, shallowRef } from 'vue'
import { ApiError } from '@/services/apiCore'
import { liveTripApi, type LiveTrip } from '@/services/liveTripApi'
import type { LatLng } from '@/utils/geo'

/** How often the page asks again while the link still shows something. */
export const LIVE_TRIP_POLL_MS = 15_000

/** Why the page shows no drive: the link is unknown, or the server could not be reached. */
export type LiveTripProblem = 'unknown' | 'unreachable'

/**
 * A live trip link's page: asks what the link shows now and every LIVE_TRIP_POLL_MS after, until
 * the drive ends or the link turns out unknown. The route grows with every position the page sees
 * as well as with what the server kept, so it keeps up between the car's fixes.
 */
export function useLiveTrip(token: string) {
  const trip = shallowRef<LiveTrip | null>(null)
  const route = ref<LatLng[]>([])
  const problem = ref<LiveTripProblem | null>(token ? null : 'unknown')
  let timer: ReturnType<typeof setTimeout> | null = null
  let stopped = false

  function addToRoute(next: LiveTrip) {
    const fromServer = next.trail.map((p): LatLng => [p.latitude, p.longitude])
    const points = fromServer.length >= route.value.length ? fromServer : [...route.value]
    if (next.position) {
      const last = points[points.length - 1]
      const here: LatLng = [next.position.latitude, next.position.longitude]
      if (!last || last[0] !== here[0] || last[1] !== here[1]) points.push(here)
    }
    route.value = points
  }

  async function poll() {
    timer = null
    try {
      const next = await liveTripApi.read(token)
      if (stopped) return
      problem.value = null
      trip.value = next
      if (next.state === 'driving') addToRoute(next)
      if (next.state === 'ended') return
    } catch (e) {
      if (stopped) return
      if (e instanceof ApiError && e.status === 404) {
        problem.value = 'unknown'
        return
      }
      problem.value = 'unreachable'
    }
    timer = setTimeout(() => void poll(), LIVE_TRIP_POLL_MS)
  }

  if (token) void poll()

  onBeforeUnmount(() => {
    stopped = true
    if (timer) clearTimeout(timer)
  })

  return { trip, route, problem }
}
