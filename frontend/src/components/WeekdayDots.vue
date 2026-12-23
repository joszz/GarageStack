<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import type { IsoWeekday } from '@/services/climateScheduleApi'
import { WEEKDAYS, daysSummary, weekdayName } from '@/utils/climateSchedule'

// The week as seven letters, the days something repeats on filled in. A screen reader hears the
// days in words instead ("Weekdays").
const props = defineProps<{ days: readonly IsoWeekday[] }>()

const { t } = useI18n()
const summary = computed(() => daysSummary(props.days, t))
</script>

<template>
  <span class="weekday-dots" role="img" :aria-label="summary" :title="summary">
    <span
      v-for="day in WEEKDAYS"
      :key="day"
      class="weekday-dots__day"
      :class="{ 'weekday-dots__day--on': days.includes(day) }"
      >{{ weekdayName(day, 'narrow') }}</span
    >
  </span>
</template>
