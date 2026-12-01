<script setup lang="ts">
import { useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { useUnits } from '@/composables/useUnits'
import { useConnection } from '@/composables/useConnection'
import { dayLabel, type AgendaEntry } from '@/utils/agenda'
import { runLabel, settingsSummary } from '@/utils/climateSchedule'
import { CLIMATE_MODE_ICONS } from '@/utils/climate'
import { ODOMETER_FORMAT } from '@/utils/units'

// The planner's "Coming up": when each next thing is, what it is, and a line more about it. A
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
const headingId = useId()

// Changing a schedule needs the server; a maintenance item's history is read from what is kept.
function opens(entry: AgendaEntry): boolean {
  if (entry.kind === 'climate') return connection.reachable
  return entry.kind === 'maintenance'
}

function pick(entry: AgendaEntry) {
  if (opens(entry)) emit('select', entry)
}

function when(entry: AgendaEntry): string {
  const now = new Date()
  if (entry.kind === 'climate') return runLabel(entry.at.toISOString(), now, t)
  if (entry.kind === 'apk') return dayLabel(entry.at, now, t)
  if (entry.at) return dayLabel(entry.at, now, t)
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
  <aside class="planner-agenda" :aria-labelledby="headingId">
    <h2 :id="headingId" class="planner-section__title">
      <font-awesome-icon icon="calendar-check" aria-hidden="true" />
      {{ t('planner.comingUp') }}
    </h2>
    <p v-if="entries.length === 0" class="planner-agenda__empty text-muted text-sm">
      {{ t('planner.nothingComingUp') }}
    </p>
    <ul v-else class="planner-agenda__list">
      <li v-for="entry in entries" :key="entry.key">
        <component
          :is="opens(entry) ? 'button' : 'div'"
          v-bind="opens(entry) ? { type: 'button' } : {}"
          class="planner-agenda__entry"
          :class="{
            'planner-agenda__entry--opens': opens(entry),
            'planner-agenda__entry--overdue': entry.overdue,
          }"
          @click="pick(entry)"
        >
          <span class="planner-agenda__when">{{ when(entry) }}</span>
          <span class="planner-agenda__what">
            <span class="planner-agenda__title">
              <font-awesome-icon :icon="icon(entry)" class="planner-agenda__icon" />
              {{ title(entry) }}
            </span>
            <span v-if="detail(entry)" class="planner-agenda__detail">{{ detail(entry) }}</span>
          </span>
        </component>
      </li>
    </ul>
  </aside>
</template>
