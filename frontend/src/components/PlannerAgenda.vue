<script setup lang="ts">
import { useI18n } from 'vue-i18n'
import PlannerDateTile from '@/components/PlannerDateTile.vue'
import PlannerRow from '@/components/PlannerRow.vue'
import PlannerSection from '@/components/PlannerSection.vue'
import { useUnits } from '@/composables/useUnits'
import { useConnection } from '@/composables/useConnection'
import { relativeDay, type AgendaEntry } from '@/utils/agenda'
import { runLabel, settingsSummary } from '@/utils/climateSchedule'
import { CLIMATE_MODE_ICONS } from '@/utils/climate'
import type { MaintenanceItem } from '@/services/maintenanceApi'
import { ODOMETER_FORMAT } from '@/utils/units'

// The planner's "Coming up": the day each next thing falls on, what it is, and how far off. Each
// opens where it is kept: the schedule's form, the item's history, what the RDW says.

const props = defineProps<{
  entries: readonly AgendaEntry[]
  /** The plate the APK belongs to. */
  licensePlate: string | null
}>()

const emit = defineEmits<{ select: [entry: AgendaEntry] }>()

const { t } = useI18n()
const units = useUnits()
const connection = useConnection()

// Changing a schedule needs the server; the rest is read from what is kept.
function opens(entry: AgendaEntry): boolean {
  return entry.kind !== 'climate' || connection.reachable
}

function dueDistance(item: MaintenanceItem): string | null {
  return units.value.format('distance', item.nextDueOdometerKm, ODOMETER_FORMAT)
}

function when(entry: AgendaEntry): string {
  const now = new Date()
  if (entry.kind === 'climate') return runLabel(entry.at.toISOString(), now, t)
  if (entry.kind === 'apk') return relativeDay(entry.at, now, t)
  if (entry.at) return relativeDay(entry.at, now, t)
  // Due by distance alone: at the odometer reading it comes due at.
  const distance = dueDistance(entry.item)
  return distance
    ? t('planner.atDistance', { distance })
    : t(`maintenance.status.${entry.item.dueStatus}`)
}

function icon(entry: AgendaEntry): string {
  if (entry.kind === 'climate') return CLIMATE_MODE_ICONS[entry.schedule.mode]
  return entry.kind === 'maintenance' ? 'screwdriver-wrench' : 'clipboard-check'
}

function title(entry: AgendaEntry): string {
  if (entry.kind === 'climate') return entry.schedule.name || t('planner.climate')
  return entry.kind === 'maintenance' ? entry.item.name : t('planner.apk')
}

function detail(entry: AgendaEntry): string {
  if (entry.kind === 'climate') return settingsSummary(entry.schedule, t, units.value)
  if (entry.kind === 'maintenance')
    return entry.expected
      ? t('planner.expectedAt', { distance: dueDistance(entry.item) })
      : t(`maintenance.status.${entry.item.dueStatus}`)
  return props.licensePlate ?? ''
}
</script>

<template>
  <PlannerSection class="planner-agenda" :title="t('planner.comingUp')" icon="calendar-check">
    <p v-if="entries.length === 0" class="empty-state">
      {{ t('planner.nothingComingUp') }}
    </p>
    <ul v-else class="planner-list planner-agenda__list">
      <PlannerRow
        v-for="entry in entries"
        :key="entry.key"
        class="planner-agenda__entry"
        :class="{ 'planner-agenda__entry--overdue': entry.overdue }"
        :opens="opens(entry)"
        @open="emit('select', entry)"
      >
        <template #tile>
          <PlannerDateTile v-if="entry.at" :at="entry.at" />
          <!-- Due by distance alone: no day to show. -->
          <font-awesome-icon v-else icon="road" />
        </template>
        <span class="planner-row__title">
          <font-awesome-icon :icon="icon(entry)" class="planner-agenda__icon" aria-hidden="true" />
          {{ title(entry) }}
        </span>
        <span class="planner-row__detail">
          <span class="planner-agenda__when">{{ when(entry) }}</span>
          <template v-if="detail(entry)"> · {{ detail(entry) }}</template>
        </span>
      </PlannerRow>
    </ul>
  </PlannerSection>
</template>
