import { defineStore } from 'pinia'
import { computed, ref, shallowRef } from 'vue'
import { useCarRequests } from '@/composables/useCarRequests'
import { climateRunApi, type ClimateRun } from '@/services/climateRunApi'
import type { ClimateOnMode } from '@/utils/climate'

/**
 * The active car's climate run: climate kept on longer than the car's own 10 minutes. The server
 * keeps it going and says when it changed (climateRunChanged over SignalR), so this only reads it
 * again then, and sends what the climate card asks for.
 */
export const useClimateRunStore = defineStore('climateRun', () => {
  const run = shallowRef<ClimateRun | null>(null)
  const error = ref<Error | null>(null)
  const { vehicleStore, loading, forCar } = useCarRequests(() => {
    run.value = null
  })

  const active = computed(() => (run.value?.active ? run.value : null))

  function take(answer: ClimateRun | null) {
    run.value = answer
  }

  async function fetchRun(vin: string) {
    await forCar(vin, error, () => climateRunApi.get(vin), take)
  }

  /** Starts a run of `minutes` once climate is on in `mode`; false when the server refused. */
  async function start(vin: string, mode: ClimateOnMode, minutes: number): Promise<boolean> {
    await forCar(vin, error, () => climateRunApi.start(vin, mode, minutes), take)
    return error.value === null
  }

  async function extend(vin: string) {
    await forCar(vin, error, () => climateRunApi.extend(vin), take)
  }

  async function stop(vin: string) {
    await forCar(
      vin,
      error,
      () => climateRunApi.stop(vin),
      () => fetchRun(vin),
    )
  }

  /** The server changed the run of the car `vehicleId`: read it again when that is this car. */
  function onChanged(vehicleId: number) {
    const vin = vehicleStore.activeVin
    if (vin && vehicleStore.activeVehicle?.id === vehicleId) void fetchRun(vin)
  }

  return { run, active, loading, error, fetchRun, start, extend, stop, onChanged }
})
