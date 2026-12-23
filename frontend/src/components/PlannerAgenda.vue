<script setup lang="ts">
import { useI18n } from 'vue-i18n'
import PlannerRow from '@/components/PlannerRow.vue'
import PlannerSection from '@/components/PlannerSection.vue'
import { useUnits } from '@/composables/useUnits'
import { useConnection } from '@/composables/useConnection'
import { relativeDay, type AgendaEntry } from '@/utils/agenda'
import { runLabel, settingsSummary } from '@/utils/climateSchedule'
import { CLIMATE_MODE_ICONS } from '@/utils/climate'
import { DAY_MONTH, formatDate } from '@/utils/format'
import { ODOMETER_FORMAT } from '@/utils/units'

// The planner's "Coming up": the day each next thing falls on, what it is, and how far off. A
// schedule or a maintenance item opens where it is kept; the APK only says when it runs out.

const props = defineProps<{
  entries: readonly AgendaEntry[]
  /** The plate the APK belongs to. */
  licensePlate: string | null
}>()

const emit = defineEmits<{ select: [entry: AgendaEntry] }>()

const { t } = useI18n()
const units = useUnits()
const connection = useConnection()

// Changing a schedule needs the server; a maintenance item's history is read from what is kept.
function opens(entry: AgendaEntry): boolean {
  if (entry.kind === 'climate') return connection.reachable
  return entry.kind === 'maintenance'
}

/** The day on the tile, its month under it, with the year when that is not this one. */
function tile(at: Date): { day: string; month: string } {
  const thisYear = at.getFullYear() === new Date().getFullYear()
  return {
    day: formatDate(at, { day: 'numeric' }),
    month: formatDate(at, {
      month: DAY_MONTH.month,
      ...(thisYear ? {} : { year: 'numeric' }),
    }),
  }
}

function when(entry: AgendaEntry): string {
  const now = new Date()
  if (entry.kind === 'climate') return runLabel(entry.at.toISOString(), now, t)
  if (entry.kind === 'apk') return relativeDay(entry.at, now, t)
  if (entry.at) return relativeDay(entry.at, now, t)
  // Due by distance alone: at the odometer reading it comes due at.
  const distance = units.value.format('distance', entry.item.nextDueOdometerKm, ODOMETER_FORMAT)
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
  if (entry.kind === 'maintenance') return t(`maintenance.status.${entry.item.dueStatus}`)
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
          <template v-if="entry.at">
            <span class="planner-agenda__day">{{ tile(entry.at).day }}</span>
            <span class="planner-agenda__month">{{ tile(entry.at).month }}</span>
          </template>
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
