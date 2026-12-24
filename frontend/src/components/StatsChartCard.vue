<script lang="ts">
/** The chart kinds this card can draw, so bar data never has to pose as line data. */
export type StatsChartType = 'line' | 'bar'
</script>

<script setup lang="ts">
import { useI18n } from 'vue-i18n'
import { Chart } from 'vue-chartjs'
import type { ChartData, ChartOptions } from 'chart.js'
import {
  Chart as ChartJS,
  CategoryScale,
  LinearScale,
  PointElement,
  LineElement,
  LineController,
  BarElement,
  BarController,
  Title,
  Tooltip,
  Legend,
  Filler,
} from 'chart.js'

// Registered once, at module scope, by the only component that renders charts.
ChartJS.register(
  CategoryScale,
  LinearScale,
  PointElement,
  LineElement,
  LineController,
  BarElement,
  BarController,
  Title,
  Tooltip,
  Legend,
  Filler,
)

defineProps<{
  title: string
  icon: string
  type: StatsChartType
  data: ChartData<StatsChartType>
  options: ChartOptions<StatsChartType>
  showInfo: boolean
}>()

defineEmits<{ info: [] }>()

const { t } = useI18n()
</script>

<template>
  <div class="chart-container">
    <button
      v-if="showInfo"
      class="card-info-btn"
      :aria-label="t('dashboard.cardInfoBtn')"
      @click.stop="$emit('info')"
    >
      <font-awesome-icon icon="circle-info" />
    </button>
    <h2 class="card-title">
      <font-awesome-icon :icon="icon" />
      {{ title }}
    </h2>
    <!-- Chart.js sizes the canvas from this box, so a chart with maintainAspectRatio: false
         takes its height from CSS here instead of from the title above it. A finger held on the
         plot reads its tooltip, so it does not open the layout editor (useLongPress). -->
    <div class="chart-container__plot long-press-exempt">
      <Chart :type="type" :data="data" :options="options" :aria-label="title" />
    </div>
  </div>
</template>
