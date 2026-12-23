<script setup lang="ts">
import { computed } from 'vue'
import { DAY_MONTH, formatDate } from '@/utils/format'

// A day on a planner row's tile: the day of the month, its month under it, with the year when that
// is not this one.
const props = defineProps<{ at: Date }>()

const day = computed(() => formatDate(props.at, { day: 'numeric' }))
const month = computed(() => {
  const thisYear = props.at.getFullYear() === new Date().getFullYear()
  return formatDate(props.at, {
    month: DAY_MONTH.month,
    ...(thisYear ? {} : { year: 'numeric' }),
  })
})
</script>

<template>
  <span class="planner-date__day">{{ day }}</span>
  <span class="planner-date__month">{{ month }}</span>
</template>
