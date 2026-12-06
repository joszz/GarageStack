<script setup lang="ts">
import { computed, toRef } from 'vue'
import { useI18n } from 'vue-i18n'
import type { FavouriteRoute } from '@/services/favouriteRoutesApi'
import type { TripLogEntry } from '@/services/tripLogApi'
import type { CounterScale } from '@/utils/energy'
import type { DetailFigure } from '@/utils/detailFigures'
import { summaryEfficiency } from '@/utils/favouriteRoutes'
import { formatDurationMs } from '@/utils/tripRows'
import { formatDate } from '@/utils/format'
import { useUnits } from '@/composables/useUnits'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { useConnection } from '@/composables/useConnection'
import { useRouteRunsChart } from '@/composables/useRouteRunsChart'
import DetailFigureList from './DetailFigureList.vue'
import StatsChartCard from './StatsChartCard.vue'

const props = defineProps<{
  route: FavouriteRoute
  /** Every run of the route, oldest first; null until they have come. */
  runs: readonly TripLogEntry[] | null
  runsLoading: boolean
  runsError: Error | null
  /** How the car's energy counter reads, for what each run used. */
  scale: CounterScale
}>()

const emit = defineEmits<{
  /** Asks to rename, resize or remove the route. */
  (e: 'edit'): void
  (e: 'retry'): void
}>()

const { t } = useI18n()
const units = useUnits()
const errorMessage = useErrorMessage()
const connection = useConnection()

const summary = computed(() => props.route.summary)

function duration(seconds: number | null) {
  return seconds === null ? null : { value: formatDurationMs(seconds * 1000, t), unit: '' }
}

function runDate(id: number | null): string | null {
  const run = props.runs?.find((r) => r.id === id)
  return run ? formatDate(run.startedAt) : null
}

function efficiencyMeasure(used: ReturnType<typeof summaryEfficiency>) {
  return used ? units.value.measure(used.quantity, used.metric) : null
}

// Consumption only where the car's counter gives one (a plain hybrid's fuel); the rest always show.
const figures = computed((): DetailFigure[] => {
  const s = summary.value
  const fastestOn = runDate(s.fastestTripId)
  const slowestOn = runDate(s.slowestTripId)
  const all: DetailFigure[] = [
    {
      key: 'typical',
      icon: 'clock',
      label: t('routes.typical'),
      measure: duration(s.typicalSeconds),
      title: t('routes.typicalHint'),
    },
    {
      key: 'fastest',
      icon: 'stopwatch',
      label: t('routes.fastest'),
      measure: duration(s.fastestSeconds),
      note: fastestOn ? { icon: 'calendar-days', text: fastestOn } : null,
    },
    {
      key: 'slowest',
      icon: 'hourglass-half',
      label: t('routes.slowest'),
      measure: duration(s.slowestSeconds),
      note: slowestOn ? { icon: 'calendar-days', text: slowestOn } : null,
    },
    {
      key: 'distance',
      icon: 'road',
      label: t('routes.distance'),
      measure: units.value.measure('distance', s.typicalDistanceKm),
    },
    {
      key: 'consumption',
      icon: 'leaf',
      label: t('routes.consumption'),
      measure: efficiencyMeasure(summaryEfficiency(s, props.scale)),
      title: t('routes.consumptionHint'),
    },
  ]
  return all.filter((figure) => figure.key !== 'consumption' || figure.measure !== null)
})

const runs = computed(() => props.runs ?? [])
const charts = useRouteRunsChart(runs, toRef(props, 'scale'))

const lastDriven = computed(() =>
  summary.value.lastRunAt ? formatDate(summary.value.lastRunAt) : null,
)
</script>

<template>
  <article class="list-detail-item favourite-route-summary">
    <header class="list-detail-item__header">
      <h2 class="list-detail-item__title">{{ route.name }}</h2>
      <div class="list-detail-item__status">
        <span class="list-detail-item__badge badge badge-secondary">
          <font-awesome-icon :icon="route.bothWays ? 'right-left' : 'route'" />{{
            route.bothWays ? t('routes.bothWays') : t('routes.oneWay')
          }}
        </span>
        <span v-if="lastDriven" class="list-detail-item__time text-sm text-muted">{{
          t('routes.lastDriven', { date: lastDriven })
        }}</span>
      </div>
    </header>

    <p v-if="summary.runs === 0" class="text-sm text-muted">{{ t('routes.noRuns') }}</p>
    <template v-else>
      <DetailFigureList :figures="figures" />

      <StatsChartCard
        v-if="charts.duration.value"
        class="list-detail-item__chart favourite-route-summary__chart"
        :title="t('routes.chart.duration')"
        icon="clock"
        type="line"
        :data="charts.duration.value.data"
        :options="charts.duration.value.options"
        :show-info="false"
      />
      <StatsChartCard
        v-if="charts.consumption.value"
        class="list-detail-item__chart favourite-route-summary__chart"
        :title="t('routes.chart.consumption')"
        icon="leaf"
        type="line"
        :data="charts.consumption.value.data"
        :options="charts.consumption.value.options"
        :show-info="false"
      />

      <!-- The charts read every run; the list below the summary is the trip log's own. -->
      <p v-if="runsError" class="text-sm text-danger" role="alert">
        {{ errorMessage(runsError) }}
        <button type="button" class="btn btn-outline-secondary btn-sm" @click="emit('retry')">
          {{ t('common.retry') }}
        </button>
      </p>
      <p v-else-if="runsLoading && !props.runs" class="text-sm text-muted" aria-live="polite">
        {{ t('common.loading') }}
      </p>
    </template>

    <div v-if="connection.reachable" class="favourite-route-summary__actions">
      <button type="button" class="btn btn-outline-secondary btn-sm" @click="emit('edit')">
        <font-awesome-icon icon="pen-to-square" />{{ t('routes.edit') }}
      </button>
    </div>
  </article>
</template>
