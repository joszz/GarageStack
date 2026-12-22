<script setup lang="ts">
import '@/assets/climateSchedules.css'
import { onMounted, computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useVehicleStore } from '@/stores/vehicle'
import { useClimateSchedulesStore } from '@/stores/climateSchedules'
import { useCommutePlacesStore } from '@/stores/commutePlaces'
import StatusCard from '@/components/StatusCard.vue'
import PlannerSection from '@/components/PlannerSection.vue'
import ClimateScheduleFormModal from '@/components/ClimateScheduleFormModal.vue'
import type { ClimateSchedule } from '@/services/climateScheduleApi'
import {
  daysSummary,
  departureLabel,
  needsAttention,
  runLabel,
  settingsSummary,
} from '@/utils/climateSchedule'
import { commutePlaceName } from '@/utils/commutePlaces'
import { CLIMATE_MODE_ICONS } from '@/utils/climate'
import { formatTimeOfDay } from '@/utils/format'
import { useUnits } from '@/composables/useUnits'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { useReconnect } from '@/composables/useReconnect'
import { useConnection } from '@/composables/useConnection'

// The planner's climate schedules: the times the server switches climate on. A card opens the
// schedule to change it; the planner's agenda opens it too, and its header's add button opens
// the form.

const { t } = useI18n()
const vehicleStore = useVehicleStore()
const store = useClimateSchedulesStore()
const placesStore = useCommutePlacesStore()
// Changing a schedule needs the server: without it the schedules are only read.
const connection = useConnection()
const units = useUnits()
const errorMessage = useErrorMessage()

const vin = computed(() => vehicleStore.activeVin)

const formOpen = ref(false)
const editing = ref<ClimateSchedule | null>(null)

async function loadSchedules(v: string) {
  await store.fetchSchedules(v)
  // A schedule before leaving names its place.
  if (store.schedules.some((s) => s.placeId !== null)) void placesStore.fetchPlaces(v)
}

async function load() {
  await vehicleStore.fetchVehicles()
  if (vin.value) await loadSchedules(vin.value)
}

onMounted(load)
// Back from offline: the server's schedules replace the saved ones.
useReconnect(load)

watch(vin, (v) => {
  if (v) void loadSchedules(v)
})

function openAdd() {
  editing.value = null
  formOpen.value = true
}

function openEdit(schedule: ClimateSchedule) {
  if (!connection.reachable) return
  editing.value = schedule
  formOpen.value = true
}

function label(schedule: ClimateSchedule): string {
  const days = daysSummary(schedule.days, t)
  return schedule.name ? `${schedule.name} · ${days}` : days
}

// What it sets, then when it runs next: the line a row is told apart by.
// The set time, or how long before leaving its place.
function startText(schedule: ClimateSchedule): string {
  if (schedule.departureLeadMinutes === null) return formatTimeOfDay(schedule.startTime)
  const place = placesStore.places.find((p) => p.id === schedule.placeId)
  return departureLabel(schedule.departureLeadMinutes, place ? commutePlaceName(place, t) : null, t)
}

function note(schedule: ClimateSchedule): string {
  const when = schedule.nextRunUtc
    ? t('climateSchedules.nextRun', { when: runLabel(schedule.nextRunUtc, new Date(), t) })
    : t('climateSchedules.off')
  return `${settingsSummary(schedule, t, units.value)} · ${when}`
}

function variant(schedule: ClimateSchedule): 'info' | 'warning' | undefined {
  if (!schedule.enabled) return undefined
  return needsAttention(schedule) ? 'warning' : 'info'
}

defineExpose({ openAdd, openEdit })
</script>

<template>
  <PlannerSection :title="t('climateSchedules.title')" icon="calendar-days">
    <div v-if="store.itemsError" class="empty-state text-danger" role="alert">
      {{ errorMessage(store.itemsError) }}
    </div>
    <div v-else-if="!store.loading && store.schedules.length === 0" class="empty-state">
      {{ t('climateSchedules.empty') }}
    </div>
    <div v-else class="status-card-list">
      <StatusCard
        v-for="schedule in store.schedules"
        :key="schedule.id"
        :icon="CLIMATE_MODE_ICONS[schedule.mode]"
        :label="label(schedule)"
        :value="startText(schedule)"
        :note="note(schedule)"
        :variant="variant(schedule)"
        :clickable="connection.reachable"
        @click="openEdit(schedule)"
      />
    </div>

    <ClimateScheduleFormModal
      v-if="vin"
      :open="formOpen"
      :vin="vin"
      :schedule="editing"
      @close="formOpen = false"
    />
  </PlannerSection>
</template>
