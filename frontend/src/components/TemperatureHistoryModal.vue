<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import DetailModal from './DetailModal.vue'
import DetailListItem from './DetailListItem.vue'
import StatsChartCard from './StatsChartCard.vue'
import { vehicleApi } from '@/services/vehicleApi'
import { useVehicleStore } from '@/stores/vehicle'
import { HISTORY_DAYS, recentDailyStats, useHistoryDays } from '@/composables/useHistoryDays'
import { useOutsideTemperatureChart } from '@/composables/useStatisticsCharts'
import { useTemperatureCurveChart } from '@/composables/useTemperatureCurveChart'
import { useUnits } from '@/composables/useUnits'
import { DAY_MONTH, formatDate, formatNumber } from '@/utils/format'
import { parseLocalDate } from '@/utils/period'
import { highestDay, lowestDay, type DayReading } from '@/utils/statistics'
import { FREEZING_C } from '@/utils/temperature'

// The temperature in the car and outside it, opened from the car diagram: now, over the last two
// days, and how cold and warm it got outside each day of the last month.
const props = defineProps<{ open: boolean }>()
const emit = defineEmits<{ close: [] }>()

/** The hours the API answers for when it is not told a period. */
const CURVE_HOURS = 48

const { t } = useI18n()
const vehicleStore = useVehicleStore()
const units = useUnits()

const {
  data: loaded,
  days,
  loading,
  loadError,
  grouping,
  buckets,
} = useHistoryDays(
  () => props.open,
  async (vin) => {
    const [curve, stats] = await Promise.all([vehicleApi.temperatures(vin), recentDailyStats(vin)])
    return { curve, stats }
  },
  ({ stats }) => stats,
)

const curveChart = useTemperatureCurveChart(computed(() => loaded.value?.curve ?? []))
const monthChart = useOutsideTemperatureChart(buckets, grouping)

const degrees = (celsius: number) => units.value.format('temperature', celsius)!

interface Row {
  key: string
  icon: string
  label: string
  value: string
}

// How far apart the two are, worked out in the shown unit: a difference has no zero point, so
// converting it as a temperature would add Fahrenheit's 32.
function difference(inside: number, outside: number): Row | null {
  const u = units.value
  const apart = formatNumber(
    Math.abs(u.convert('temperature', inside) - u.convert('temperature', outside)),
    u.decimals('temperature'),
  )
  if (inside === outside) return null
  return {
    key: 'difference',
    icon: 'right-left',
    label: t(`temperatureHistory.${inside > outside ? 'warmerInside' : 'colderInside'}`),
    value: `${apart} ${u.symbol('temperature')}`,
  }
}

const nowRows = computed((): Row[] => {
  const inside = vehicleStore.currentStatus?.interiorTemperature ?? null
  const outside = vehicleStore.currentStatus?.exteriorTemperature ?? null
  const rows: (Row | null)[] = [
    inside === null
      ? null
      : {
          key: 'inside',
          icon: 'thermometer-half',
          label: t('vehicle.temperature.inside'),
          value: degrees(inside),
        },
    outside === null
      ? null
      : {
          key: 'outside',
          icon: 'temperature-low',
          label: t('vehicle.temperature.outside'),
          value: degrees(outside),
        },
    inside === null || outside === null ? null : difference(inside, outside),
  ]
  return rows.filter((row) => row !== null)
})

function dayRow(key: string, icon: string, day: DayReading | null): Row | null {
  if (!day) return null
  const date = parseLocalDate(day.date)
  return {
    key,
    icon,
    label: t(`temperatureHistory.${key}`, { date: date ? formatDate(date, DAY_MONTH) : day.date }),
    value: degrees(day.value),
  }
}

const freezingDays = computed(
  () =>
    days.value.filter(({ exteriorTemperatureLow: low }) => low != null && low <= FREEZING_C).length,
)

const monthRows = computed((): Row[] =>
  [
    dayRow(
      'coldestOn',
      'temperature-low',
      lowestDay(days.value, (d) => d.exteriorTemperatureLow ?? null),
    ),
    dayRow(
      'warmestOn',
      'sun',
      highestDay(days.value, (d) => d.exteriorTemperatureHigh ?? null),
    ),
    dayRow(
      'warmestInsideOn',
      'temperature-arrow-up',
      highestDay(days.value, (d) => d.interiorTemperatureHigh ?? null),
    ),
    freezingDays.value === 0
      ? null
      : {
          key: 'freezingDays',
          icon: 'snowflake',
          label: t('temperatureHistory.freezingDays', {
            degrees: units.value.format('temperature', FREEZING_C, { decimals: 0 }),
          }),
          value: t('temperatureHistory.days', { count: freezingDays.value }, freezingDays.value),
        },
  ].filter((row) => row !== null),
)
</script>

<template>
  <DetailModal :open="open" :title="t('temperatureHistory.title')" wide @close="emit('close')">
    <section v-if="nowRows.length" class="detail-modal__section">
      <div class="detail-modal__section-title">{{ t('temperatureHistory.nowTitle') }}</div>
      <div class="detail-list">
        <DetailListItem
          v-for="row in nowRows"
          :key="row.key"
          :icon="row.icon"
          :label="row.label"
          :value="row.value"
        />
      </div>
    </section>

    <!-- The history loads under what the car reports now, which is there at once. -->
    <p v-if="loading" class="detail-modal__section text-muted text-sm" role="status">
      <font-awesome-icon icon="spinner" spin />
      {{ t('common.loading') }}
    </p>
    <p v-else-if="loadError" class="detail-modal__section text-danger text-sm" role="alert">
      {{ loadError }}
    </p>
    <template v-else-if="loaded">
      <section class="detail-modal__section form-stack">
        <template v-if="curveChart">
          <StatsChartCard
            class="chart-container--tall"
            :title="t('temperatureHistory.curveTitle', { hours: CURVE_HOURS })"
            icon="clock-rotate-left"
            type="line"
            :data="curveChart.data"
            :options="curveChart.options"
            :show-info="false"
          />
          <p class="text-muted text-sm">{{ t('temperatureHistory.curveDesc') }}</p>
        </template>
        <p v-else class="text-muted text-sm">
          {{ t('temperatureHistory.curveNoData', { hours: CURVE_HOURS }) }}
        </p>
      </section>

      <section class="detail-modal__section form-stack">
        <template v-if="monthChart.hasReadings">
          <StatsChartCard
            class="chart-container--tall"
            :title="monthChart.title"
            :icon="monthChart.icon"
            :type="monthChart.type"
            :data="monthChart.data"
            :options="monthChart.options"
            :show-info="false"
          />
          <p class="text-muted text-sm">{{ t('temperatureHistory.monthDesc') }}</p>
        </template>
        <p v-else class="text-muted text-sm">
          {{ t('temperatureHistory.monthNoData', { days: HISTORY_DAYS }) }}
        </p>
        <div v-if="monthRows.length" class="detail-list">
          <DetailListItem
            v-for="row in monthRows"
            :key="row.key"
            :icon="row.icon"
            :label="row.label"
            :value="row.value"
          />
        </div>
      </section>
    </template>
  </DetailModal>
</template>
