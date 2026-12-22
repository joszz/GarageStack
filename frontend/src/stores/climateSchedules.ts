import { defineStore } from 'pinia'
import { ref, computed } from 'vue'
import { useCarRequests } from '@/composables/useCarRequests'
import {
  climateScheduleApi,
  type ClimateSchedule,
  type ClimateScheduleRequest,
} from '@/services/climateScheduleApi'

/** The schedule's settings without what the server keeps about its runs. */
export function toRequest(schedule: ClimateSchedule): ClimateScheduleRequest {
  return {
    name: schedule.name,
    enabled: schedule.enabled,
    startTime: schedule.startTime,
    days: schedule.days,
    timeZoneId: schedule.timeZoneId,
    mode: schedule.mode,
    temperatureC: schedule.temperatureC,
    rearDefroster: schedule.rearDefroster,
    seatLeftLevel: schedule.seatLeftLevel,
    seatRightLevel: schedule.seatRightLevel,
    onlyBelowC: schedule.onlyBelowC,
    onlyAboveC: schedule.onlyAboveC,
    durationMinutes: schedule.durationMinutes,
    departureLeadMinutes: schedule.departureLeadMinutes,
    placeId: schedule.placeId,
  }
}

// Earliest time of day first, as the server lists them; "HH:mm" sorts as text.
function byStartTime(a: ClimateSchedule, b: ClimateSchedule): number {
  return a.startTime.localeCompare(b.startTime) || a.id - b.id
}

export const useClimateSchedulesStore = defineStore('climateSchedules', () => {
  const schedules = ref<ClimateSchedule[]>([])
  const itemsError = ref<Error | null>(null)
  const actionError = ref<Error | null>(null)
  // The list belongs to one car: it is dropped when the user picks another.
  const { loading, forCar } = useCarRequests(() => {
    schedules.value = []
  })

  async function fetchSchedules(vin: string) {
    await forCar(
      vin,
      itemsError,
      () => climateScheduleApi.list(vin),
      (list) => {
        schedules.value = list
      },
    )
  }

  async function createSchedule(vin: string, req: ClimateScheduleRequest) {
    await forCar(
      vin,
      actionError,
      () => climateScheduleApi.create(vin, req),
      (created) => {
        schedules.value = [...schedules.value, created].sort(byStartTime)
      },
    )
  }

  async function updateSchedule(vin: string, id: number, req: ClimateScheduleRequest) {
    await forCar(
      vin,
      actionError,
      () => climateScheduleApi.update(vin, id, req),
      (updated) => {
        schedules.value = schedules.value.map((s) => (s.id === id ? updated : s)).sort(byStartTime)
      },
    )
  }

  async function setEnabled(vin: string, schedule: ClimateSchedule, enabled: boolean) {
    await updateSchedule(vin, schedule.id, { ...toRequest(schedule), enabled })
  }

  async function deleteSchedule(vin: string, id: number) {
    await forCar(
      vin,
      actionError,
      () => climateScheduleApi.delete(vin, id),
      () => {
        schedules.value = schedules.value.filter((s) => s.id !== id)
      },
    )
  }

  const activeSchedules = computed(() => schedules.value.filter((s) => s.enabled))

  /** The switched-on schedule that runs first. */
  const nextSchedule = computed((): ClimateSchedule | null =>
    activeSchedules.value
      .filter((s) => s.nextRunUtc !== null)
      .reduce<ClimateSchedule | null>(
        (first, s) => (first === null || s.nextRunUtc! < first.nextRunUtc! ? s : first),
        null,
      ),
  )

  return {
    schedules,
    loading,
    itemsError,
    actionError,
    activeSchedules,
    nextSchedule,
    fetchSchedules,
    createSchedule,
    updateSchedule,
    setEnabled,
    deleteSchedule,
  }
})
