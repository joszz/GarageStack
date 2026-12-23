<script setup lang="ts">
import { computed, useTemplateRef } from 'vue'
import { useI18n } from 'vue-i18n'
import { useClimateSchedulesStore } from '@/stores/climateSchedules'
import { useCommutePlacesStore } from '@/stores/commutePlaces'
import PlannerRow from '@/components/PlannerRow.vue'
import StatusBadge from '@/components/StatusBadge.vue'
import WeekdayDots from '@/components/WeekdayDots.vue'
import type { ClimateSchedule } from '@/services/climateScheduleApi'
import {
  daysSummary,
  departureLabel,
  needsAttention,
  outcomeVariant,
  runLabel,
  settingsSummary,
} from '@/utils/climateSchedule'
import { commutePlaceName } from '@/utils/commutePlaces'
import { CLIMATE_MODE_ICONS } from '@/utils/climate'
import { formatTimeOfDay } from '@/utils/format'
import { useConnection } from '@/composables/useConnection'
import { useStoreAction } from '@/composables/useStoreAction'
import { useUnits } from '@/composables/useUnits'

// A climate schedule in the planner: when it starts, on which days, what it sets and when it runs
// next, with a switch to turn it on or off without opening it.

const props = defineProps<{ vin: string; schedule: ClimateSchedule }>()
const emit = defineEmits<{ open: [] }>()

const { t } = useI18n()
const store = useClimateSchedulesStore()
const placesStore = useCommutePlacesStore()
const units = useUnits()
// Changing a schedule needs the server: without it the schedules are only read.
const connection = useConnection()
const { busy, error, run } = useStoreAction(() => store.actionError)
const toggle = useTemplateRef<HTMLInputElement>('toggle')

// The set time, or how long before leaving its place.
const start = computed(() => {
  const { departureLeadMinutes, placeId, startTime } = props.schedule
  if (departureLeadMinutes === null) return formatTimeOfDay(startTime)
  const place = placesStore.places.find((p) => p.id === placeId)
  return departureLabel(departureLeadMinutes, place ? commutePlaceName(place, t) : null, t)
})

const next = computed(() =>
  props.schedule.nextRunUtc
    ? t('climateSchedules.nextRun', { when: runLabel(props.schedule.nextRunUtc, new Date(), t) })
    : t('climateSchedules.off'),
)

// How the last run went, only when it wants a look; a schedule that is off does not ask for one.
const troubled = computed(() =>
  props.schedule.enabled && needsAttention(props.schedule) ? props.schedule.lastRunOutcome : null,
)

const switchLabel = computed(
  () => `${t('climateSchedules.form.enabled')}: ${props.schedule.name || start.value}`,
)

async function setEnabled() {
  await run(() => store.setEnabled(props.vin, props.schedule, !props.schedule.enabled))
  // A refused change leaves the schedule as it was, and the switch has to say so again.
  if (toggle.value) toggle.value.checked = props.schedule.enabled
}
</script>

<template>
  <PlannerRow :opens="connection.reachable" :off="!schedule.enabled" @open="emit('open')">
    <template #tile>
      <font-awesome-icon :icon="CLIMATE_MODE_ICONS[schedule.mode]" />
    </template>
    <span class="planner-row__heading">
      <span class="planner-row__title planner-row__title--lead">{{ start }}</span>
      <span v-if="schedule.name" class="planner-row__name">{{ schedule.name }}</span>
      <StatusBadge v-if="troubled" :variant="outcomeVariant(troubled)">
        {{ t(`climateSchedules.outcome.${troubled}`) }}
      </StatusBadge>
    </span>
    <WeekdayDots v-if="schedule.days.length > 0" :days="schedule.days" />
    <span v-else class="planner-row__detail">{{ daysSummary(schedule.days, t) }}</span>
    <span class="planner-row__detail">{{ settingsSummary(schedule, t, units) }}</span>
    <span class="planner-row__detail">{{ next }}</span>
    <span v-if="error" class="planner-row__detail text-danger" role="alert">{{ error }}</span>
    <template #trailing>
      <div class="form-check form-switch">
        <input
          ref="toggle"
          class="form-check-input"
          type="checkbox"
          role="switch"
          :checked="schedule.enabled"
          :disabled="busy || !connection.reachable"
          :aria-label="switchLabel"
          @change="setEnabled"
        />
      </div>
    </template>
  </PlannerRow>
</template>
