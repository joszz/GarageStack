<script setup lang="ts">
import '@/assets/climateSchedules.css'
import { onMounted, computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useVehicleStore } from '@/stores/vehicle'
import { useClimateSchedulesStore } from '@/stores/climateSchedules'
import { useCommutePlacesStore } from '@/stores/commutePlaces'
import PlannerSection from '@/components/PlannerSection.vue'
import ClimateScheduleRow from '@/components/ClimateScheduleRow.vue'
import ClimateScheduleFormModal from '@/components/ClimateScheduleFormModal.vue'
import type { ClimateSchedule } from '@/services/climateScheduleApi'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { useReconnect } from '@/composables/useReconnect'
import { useConnection } from '@/composables/useConnection'

// The planner's climate schedules: the times the server switches climate on. A row opens the
// schedule to change it; the planner's agenda opens it too, and its header's add button opens
// the form.

const { t } = useI18n()
const vehicleStore = useVehicleStore()
const store = useClimateSchedulesStore()
const placesStore = useCommutePlacesStore()
// Changing a schedule needs the server: without it the schedules are only read.
const connection = useConnection()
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

defineExpose({ openAdd, openEdit })
</script>

<template>
  <PlannerSection
    :title="t('climateSchedules.title')"
    icon="calendar-days"
    :summary="
      store.schedules.length > 0
        ? t('climateSchedules.activeCount', store.activeSchedules.length)
        : undefined
    "
  >
    <div v-if="store.itemsError" class="empty-state text-danger" role="alert">
      {{ errorMessage(store.itemsError) }}
    </div>
    <div v-else-if="!store.loading && store.schedules.length === 0" class="empty-state">
      {{ t('climateSchedules.empty') }}
    </div>
    <ul v-else-if="vin" class="planner-list">
      <ClimateScheduleRow
        v-for="schedule in store.schedules"
        :key="schedule.id"
        :vin="vin"
        :schedule="schedule"
        @open="openEdit(schedule)"
      />
    </ul>

    <ClimateScheduleFormModal
      v-if="vin"
      :open="formOpen"
      :vin="vin"
      :schedule="editing"
      @close="formOpen = false"
    />
  </PlannerSection>
</template>
