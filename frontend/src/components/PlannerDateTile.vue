<script setup lang="ts">
import { computed } from 'vue'
import { DAY_MONTH, formatDate } from '@/utils/format'

// A day on a planner row's tile: the day of the month, its month under it, with the year when that
// is not this one. The two are formatted apart: together some languages put a word between them
// ("jan. de 2027" in Portuguese), which does not fit the tile.
const props = defineProps<{ at: Date }>()

const day = computed(() => formatDate(props.at, { day: 'numeric' }))
const month = computed(() => {
  const thisYear = props.at.getFullYear() === new Date().getFullYear()
  const name = formatDate(props.at, { month: DAY_MONTH.month })
  return thisYear ? name : `${name} ${formatDate(props.at, { year: 'numeric' })}`
})
</script>

<template>
  <span class="planner-date__day">{{ day }}</span>
  <span class="planner-date__month">{{ month }}</span>
</template>
