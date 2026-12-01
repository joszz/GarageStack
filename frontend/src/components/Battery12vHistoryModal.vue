<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import DetailModal from './DetailModal.vue'
import DetailListItem from './DetailListItem.vue'
import StatsChartCard from './StatsChartCard.vue'
import { vehicleApi, type DailyStat } from '@/services/vehicleApi'
import { useVehicleStore } from '@/stores/vehicle'
import { useStatisticsCharts } from '@/composables/useStatisticsCharts'
import { useAuxBatteryWarning } from '@/composables/useAuxBatteryWarning'
import { useAsyncRequest } from '@/composables/useAsyncRequest'
import { browserTimeZone, localDateKey } from '@/utils/dates'
import { parseLocalDate } from '@/utils/period'
import { DAY_MONTH, formatDate, formatNumber } from '@/utils/format'
import {
  batteryDaysBelow,
  batteryVoltageChange,
  bucketDays,
  lowestBatteryDay,
} from '@/utils/statistics'
import type { StatsGrouping } from '@/utils/statsPeriod'

// The 12 V battery over the last month, opened from its dashboard card: where it rested each day
// (its lowest reading parked), against the level the low-12V notification warns below. A battery
// that keeps sinking, or dips below that level, is weak or being drained.
const props = defineProps<{ open: boolean }>()
const emit = defineEmits<{ close: [] }>()

const HISTORY_DAYS = 30

const { t } = useI18n()
const vehicleStore = useVehicleStore()
const warning = useAuxBatteryWarning()

const days = ref<DailyStat[] | null>(null)
const { loading, error: loadError, run } = useAsyncRequest()

watch(
  () => props.open,
  (open) => {
    const vin = vehicleStore.activeVin
    if (!open || !vin) return
    void warning.ensureLoaded(vin)
    const today = new Date()
    const first = new Date(
      today.getFullYear(),
      today.getMonth(),
      today.getDate() - HISTORY_DAYS + 1,
    )
    void run(
      () => vehicleApi.dailyStats(vin, localDateKey(first), localDateKey(today), browserTimeZone()),
      (result) => (days.value = result),
    )
  },
)

// The statistics page's own 12 V chart, over these days.
const grouping = ref<StatsGrouping>('day')
const buckets = computed(() => bucketDays(days.value ?? [], grouping.value))
const charts = useStatisticsCharts(
  buckets,
  grouping,
  computed(() => vehicleStore.effectiveVehicleType),
  computed(() => vehicleStore.energyCounterScale),
  warning.volts,
)
const chart = computed(() => charts.value.find((c) => c.id === 'battery12vChart')!)

const volts = (value: number) => `${formatNumber(value)} V`

const lowest = computed(() => {
  const day = lowestBatteryDay(days.value ?? [])
  if (!day) return null
  const date = parseLocalDate(day.date)
  return { volts: volts(day.volts), date: date ? formatDate(date, DAY_MONTH) : day.date }
})

const below = computed(() => {
  const level = warning.volts.value
  if (level === null) return null
  return {
    level: volts(level),
    days: batteryDaysBelow(days.value ?? [], level),
  }
})

// Within a tenth of a volt over the month is a battery holding steady: a cold night alone moves
// its lowest reading that much.
const STEADY_VOLTS = 0.1

const trend = computed(() => {
  const change = batteryVoltageChange(days.value ?? [])
  if (change === null) return null
  // Hundredths, as the statistics page's 12 V trend shows it: a week's average moves by less than
  // the tenth a single reading does.
  const sign = change > 0 ? '+' : change < 0 ? '−' : '±'
  const text = `${sign}${formatNumber(Math.abs(change), 2)} V`
  if (Math.abs(change) <= STEADY_VOLTS) return { text, key: 'steady', alert: false }
  return change < 0 ? { text, key: 'dropping', alert: true } : { text, key: 'rising', alert: false }
})
</script>

<template>
  <DetailModal :open="open" :title="t('battery12vHistory.title')" wide @close="emit('close')">
    <p v-if="loading" class="text-muted text-sm" role="status">
      <font-awesome-icon icon="spinner" spin />
      {{ t('common.loading') }}
    </p>
    <p v-else-if="loadError" class="text-danger text-sm" role="alert">
      {{ loadError }}
    </p>
    <template v-else-if="days">
      <section class="detail-modal__section form-stack">
        <p class="text-muted text-sm">{{ t('battery12vHistory.chartDesc') }}</p>
        <StatsChartCard
          v-if="chart.applicable"
          :title="chart.title"
          :icon="chart.icon"
          :type="chart.type"
          :data="chart.data"
          :options="chart.options"
          :show-info="false"
        />
        <p v-else class="text-muted text-sm">{{ t('battery12vHistory.noData') }}</p>
      </section>

      <section v-if="lowest" class="detail-modal__section">
        <div class="detail-modal__section-title">{{ t('battery12vHistory.monthTitle') }}</div>
        <div class="detail-list">
          <DetailListItem
            icon="battery-three-quarters"
            :label="t('battery12vHistory.lowest', { date: lowest.date })"
            :value="lowest.volts"
            :alert="below !== null && below.days > 0"
          />
          <DetailListItem
            v-if="below"
            icon="triangle-exclamation"
            :label="t('battery12vHistory.belowWarning', { volts: below.level })"
            :value="t('battery12vHistory.days', { count: below.days }, below.days)"
            :alert="below.days > 0"
          />
          <DetailListItem
            v-if="trend"
            :icon="trend.alert ? 'arrow-trend-down' : 'check'"
            :label="t(`battery12vHistory.trend.${trend.key}`)"
            :value="trend.text"
            :alert="trend.alert"
          />
        </div>
        <p class="detail-modal__hint">{{ t('battery12vHistory.guide') }}</p>
      </section>
    </template>
  </DetailModal>
</template>
