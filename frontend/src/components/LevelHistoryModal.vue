<script setup lang="ts">
import { computed, toRef } from 'vue'
import { useI18n } from 'vue-i18n'
import DetailModal from './DetailModal.vue'
import DetailListItem from './DetailListItem.vue'
import StatsChartCard from './StatsChartCard.vue'
import StatusBadge from './StatusBadge.vue'
import { useVehicleStore } from '@/stores/vehicle'
import {
  useLevelChart,
  useStatisticsCharts,
  type LevelKind,
} from '@/composables/useStatisticsCharts'
import { useLevelDetails } from '@/composables/useLevelDetails'
import { HISTORY_DAYS, recentDailyStats, useHistoryDays } from '@/composables/useHistoryDays'
import { dailyCounterTotal, energyUnit } from '@/utils/energy'

// The tank's or the battery's level now and over the last month, opened from the car diagram,
// with what the trip computer counted used per day where its counter measures this level.
const props = defineProps<{ open: boolean; level: LevelKind }>()
const emit = defineEmits<{ close: [] }>()

const { t } = useI18n()
const vehicleStore = useVehicleStore()
const level = toRef(props, 'level')

const {
  data: loaded,
  days,
  loading,
  loadError,
  grouping,
  buckets,
} = useHistoryDays(
  () => props.open,
  recentDailyStats,
  (stats) => stats,
)

const details = useLevelDetails(level)

const vehicleType = computed(() => vehicleStore.effectiveVehicleType)
const energyCounterScale = computed(() => vehicleStore.energyCounterScale)
const levelChart = useLevelChart(buckets, grouping, level)

// The daily counter holds fuel on a plain hybrid and the traction battery's energy on a car that
// plugs in (utils/energy), so it belongs with whichever of the two levels it counts.
const charts = useStatisticsCharts(buckets, grouping, vehicleType, energyCounterScale)
const usageChart = computed(() => {
  const chart = charts.value.find((c) => c.id === 'dailyKwhChart')!
  const countsFuel = energyUnit(vehicleType.value) === 'litres'
  const countsThisLevel = countsFuel === (level.value === 'fuel')
  const hasUsage = days.value.some((d) => dailyCounterTotal(d, energyCounterScale.value) !== null)
  return chart.vehicleApplicable && countsThisLevel && hasUsage ? chart : null
})
</script>

<template>
  <DetailModal :open="open" :title="t(`levelHistory.${level}.title`)" wide @close="emit('close')">
    <section v-if="details.length" class="detail-modal__section">
      <div class="detail-modal__section-title">{{ t('levelHistory.nowTitle') }}</div>
      <div class="detail-list">
        <DetailListItem
          v-for="row in details"
          :key="row.key"
          :icon="row.icon"
          :label="row.label"
          :value="row.value"
        >
          <template v-if="row.badge" #value>
            <StatusBadge :variant="row.badge">{{ row.value }}</StatusBadge>
          </template>
        </DetailListItem>
      </div>
    </section>

    <!-- The month loads under what the car reports now, which is there at once. -->
    <p v-if="loading" class="detail-modal__section text-muted text-sm" role="status">
      <font-awesome-icon icon="spinner" spin />
      {{ t('common.loading') }}
    </p>
    <p v-else-if="loadError" class="detail-modal__section text-danger text-sm" role="alert">
      {{ loadError }}
    </p>
    <template v-else-if="loaded">
      <section class="detail-modal__section form-stack">
        <p class="text-muted text-sm">
          {{ t(`levelHistory.${level}.chartDesc`, { days: HISTORY_DAYS }) }}
        </p>
        <StatsChartCard
          v-if="levelChart.hasReadings"
          :title="levelChart.title"
          :icon="levelChart.icon"
          :type="levelChart.type"
          :data="levelChart.data"
          :options="levelChart.options"
          :show-info="false"
        />
        <p v-else class="text-muted text-sm">
          {{ t(`levelHistory.${level}.noData`, { days: HISTORY_DAYS }) }}
        </p>
      </section>

      <section v-if="usageChart" class="detail-modal__section form-stack">
        <p class="text-muted text-sm">{{ t(`levelHistory.${level}.usageDesc`) }}</p>
        <StatsChartCard
          :title="usageChart.title"
          :icon="usageChart.icon"
          :type="usageChart.type"
          :data="usageChart.data"
          :options="usageChart.options"
          :show-info="false"
        />
      </section>
    </template>
  </DetailModal>
</template>
