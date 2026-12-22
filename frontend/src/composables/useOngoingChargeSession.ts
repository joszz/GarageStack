import { shallowRef, watch, type Ref } from 'vue'
import { vehicleApi, type ChargeSession } from '@/services/vehicleApi'
import { useAsyncRequest } from './useAsyncRequest'

/** How far back to look for the session still charging: longer than any single charge. */
const LOOKBACK_MS = 48 * 60 * 60 * 1000

/**
 * The charge session in progress, from the charge history: what the car has taken in since it was
 * plugged in. Asked again whenever `refreshKey` changes (a new reading), as the session grows with
 * every one. Null until it is known, or when no session is open. `finished` is the newest one that
 * has ended, for a car that is plugged in with its charge done.
 */
export function useOngoingChargeSession(
  vin: Readonly<Ref<string | null>>,
  refreshKey: Readonly<Ref<unknown>>,
) {
  const session = shallowRef<ChargeSession | null>(null)
  const finished = shallowRef<ChargeSession | null>(null)
  const { run } = useAsyncRequest()

  async function load() {
    const car = vin.value
    if (!car) {
      session.value = null
      finished.value = null
      return
    }
    const to = new Date()
    const from = new Date(to.getTime() - LOOKBACK_MS)
    await run(
      () => vehicleApi.chargeSessions(car, from.toISOString(), to.toISOString()),
      (sessions) => {
        session.value = sessions.find((s) => s.endedAt === null) ?? null
        // Newest first, as the charge history has them.
        finished.value = sessions.find((s) => s.endedAt !== null) ?? null
      },
    )
  }

  watch([vin, refreshKey], load, { immediate: true })

  return { session, finished }
}
