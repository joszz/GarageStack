<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import PlannerDateTile from '@/components/PlannerDateTile.vue'
import PlannerRow from '@/components/PlannerRow.vue'
import PlannerSection from '@/components/PlannerSection.vue'
import ReminderFormModal from '@/components/ReminderFormModal.vue'
import { useConnection } from '@/composables/useConnection'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { useReconnect } from '@/composables/useReconnect'
import type { Reminder } from '@/services/reminderApi'
import { useRemindersStore } from '@/stores/reminders'
import { useVehicleStore } from '@/stores/vehicle'
import { relativeDay } from '@/utils/agenda'
import { localDay, startOfLocalDay } from '@/utils/dates'

// The planner's reminders: whatever else the driver wants to be told of, by date. A row opens the
// reminder to change it, tick it off or delete it; the agenda opens it too.

const { t } = useI18n()
const vehicleStore = useVehicleStore()
const store = useRemindersStore()
const errorMessage = useErrorMessage()
// Changing a reminder needs the server: without it the reminders are only read.
const connection = useConnection()

const vin = computed(() => vehicleStore.activeVin)
const formOpen = ref(false)
const editing = ref<Reminder | null>(null)

async function load() {
  await vehicleStore.fetchVehicles()
  if (vin.value) await store.fetchReminders(vin.value)
}

onMounted(load)
// Back from offline: the server's reminders replace the saved ones.
useReconnect(load)
watch(vin, (v) => {
  if (v) void store.fetchReminders(v)
})

const rows = computed(() => {
  const now = new Date()
  return store.reminders.map((reminder) => {
    const at = localDay(reminder.dueOn)
    const repeat = reminder.repeatMonths
      ? t('reminders.everyMonths', { n: reminder.repeatMonths }, reminder.repeatMonths)
      : null
    return {
      reminder,
      at,
      overdue: at < startOfLocalDay(now),
      detail: [relativeDay(at, now, t), repeat].filter(Boolean).join(' · '),
    }
  })
})

function openAdd() {
  editing.value = null
  formOpen.value = true
}

function openEdit(reminder: Reminder) {
  if (!connection.reachable) return
  editing.value = reminder
  formOpen.value = true
}

defineExpose({ openAdd, openEdit })
</script>

<template>
  <PlannerSection :title="t('reminders.title')" icon="note-sticky">
    <div v-if="store.loadError" class="empty-state text-danger" role="alert">
      {{ errorMessage(store.loadError) }}
    </div>
    <div v-else-if="!store.loading && rows.length === 0" class="empty-state">
      {{ t('reminders.empty') }}
    </div>
    <ul v-else class="planner-list">
      <PlannerRow
        v-for="row in rows"
        :key="row.reminder.id"
        :opens="connection.reachable"
        :warns="row.overdue"
        @open="openEdit(row.reminder)"
      >
        <template #tile><PlannerDateTile :at="row.at" /></template>
        <span class="planner-row__title">{{ row.reminder.name }}</span>
        <span class="planner-row__detail">{{ row.detail }}</span>
        <span v-if="row.reminder.notes" class="planner-row__detail planner-row__detail--clamped">{{
          row.reminder.notes
        }}</span>
      </PlannerRow>
    </ul>

    <ReminderFormModal
      v-if="vin"
      :open="formOpen"
      :vin="vin"
      :reminder="editing"
      @close="formOpen = false"
    />
  </PlannerSection>
</template>
