<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import PlannerRow from '@/components/PlannerRow.vue'
import StatusBadge from '@/components/StatusBadge.vue'
import type { MaintenanceItem } from '@/services/maintenanceApi'
import { localDay } from '@/utils/dates'
import { DAY_MONTH, formatDate } from '@/utils/format'
import {
  dueStatusVariant,
  expectsBeforeDueDate,
  formatIntervalSummary,
  formatNextDue,
  intervalUsed,
} from '@/utils/maintenance'
import { useUnits } from '@/composables/useUnits'

// A maintenance item in the planner: its interval, how much of that has passed, and when it is
// due next. One without a service on record says what it takes to start counting.

const props = defineProps<{ item: MaintenanceItem }>()
const emit = defineEmits<{ open: [] }>()

const { t } = useI18n()
const units = useUnits()

const status = computed(() => t(`maintenance.status.${props.item.dueStatus}`))
const variant = computed(() => dueStatusVariant(props.item.dueStatus))
const used = computed(() => intervalUsed(props.item))
// Due by distance: around when that will be, at the pace the car is driven.
const expected = computed(() => {
  const { expectedDueDate } = props.item
  return expectedDueDate && expectsBeforeDueDate(props.item)
    ? t('maintenance.expectedAround', {
        date: formatDate(localDay(expectedDueDate), { ...DAY_MONTH, year: 'numeric' }),
      })
    : null
})

const due = computed(() => {
  if (props.item.dueStatus === 'unknown') return t('maintenance.startCounting')
  const when = formatNextDue(props.item, t, units.value)
  return when ? t('maintenance.nextDue', { when }) : null
})
</script>

<template>
  <PlannerRow opens @open="emit('open')">
    <template #tile>
      <font-awesome-icon icon="screwdriver-wrench" />
    </template>
    <span class="planner-row__heading">
      <span class="planner-row__title">{{ item.name }}</span>
      <StatusBadge :variant="variant">{{ status }}</StatusBadge>
    </span>
    <span class="planner-row__detail">{{ formatIntervalSummary(item, t, units) }}</span>
    <progress
      v-if="used !== null"
      class="share-bar"
      :class="`share-bar--${variant}`"
      max="1"
      :value="used"
      :aria-label="t('maintenance.intervalUsed')"
    />
    <span v-if="due" class="planner-row__detail">{{ due }}</span>
    <span v-if="expected" class="planner-row__detail">{{ expected }}</span>
  </PlannerRow>
</template>
