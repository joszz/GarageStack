import { computed } from 'vue'
import { useVehicleStore } from '@/stores/vehicle'
import { useRdwStore } from '@/stores/rdw'
import { useConnection } from '@/composables/useConnection'
import type { CardDataContext } from './registry'

/**
 * The live context the registry's hasData predicates read, straight from the vehicle store.
 * Null until the first status arrives, which is also the point before which no card can claim
 * to have anything to show.
 */
export function useCardData() {
  const store = useVehicleStore()
  const rdw = useRdwStore()
  const connection = useConnection()

  return computed((): CardDataContext | null => {
    const status = store.currentStatus
    if (!status) return null
    return {
      status,
      vehicleType: store.effectiveVehicleType,
      latestTrip: store.latestTrip,
      rdwPlateSet: rdw.hasPlate,
      todayStat: store.todayStat,
      counterScale: store.energyCounterScale,
      reachable: connection.reachable,
    }
  })
}
