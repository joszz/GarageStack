<script setup lang="ts">
import '@/assets/statistics.css'
import { onMounted, computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useVehicleStore } from '@/stores/vehicle'
import { useDashboardSettingsStore } from '@/stores/settingsDashboard'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { defaultStatsInsights, defaultStatsCharts } from '@/stores/settingsShared'
import type { StatsInsightId, StatsChartId } from '@/stores/settingsShared'
import type { Quantity } from '@/utils/units'
import { vehicleApi } from '@/services/vehicleApi'
import type { ChargeSession, VehicleAggregateStats } from '@/services/vehicleApi'
import { visitedPlacesApi, type VisitedPlace } from '@/services/visitedPlacesApi'
import { useCommutePlacesStore } from '@/stores/commutePlaces'
import CardInfoWrap from '@/components/CardInfoWrap.vue'
import DetailModal from '@/components/DetailModal.vue'
import PeriodFilterPanel from '@/components/PeriodFilterPanel.vue'
import StatsMonthTable from '@/components/StatsMonthTable.vue'
import VisitedPlacesModal from '@/components/VisitedPlacesModal.vue'
import SkeletonCard from '@/components/SkeletonCard.vue'
import SkeletonChart from '@/components/SkeletonChart.vue'
import StatusCard from '@/components/StatusCard.vue'
import StatsChartCard from '@/components/StatsChartCard.vue'
import EditableCardSlot from '@/components/EditableCardSlot.vue'
import EditLayoutButton from '@/components/EditLayoutButton.vue'
import { approximately, formatChange, formatHour, formatNumber } from '@/utils/format'
import { newestRequest } from '@/utils/newestRequest'
import { resolveStatsPeriod } from '@/utils/statsPeriod'
import { formatPeriodRange, periodQuery, STATS_PERIOD } from '@/utils/period'
import {
  counterOverDistance,
  efficiency,
  energyUnit,
  litres,
  MIN_EFFICIENCY_DISTANCE_KM,
} from '@/utils/energy'
import { burnsFuel, mayPlugIn, plugsIn } from '@/utils/vehicleType'
import {
  chargeHabit,
  chargePairs,
  fullBatteryRangeKm,
  typicalDistanceBetweenCharges,
} from '@/utils/chargeStatistics'
import {
  averageMovingSpeedKmh,
  averageTripKm as averageTripDistanceKm,
  batteryVoltageChange,
  bucketDays,
  hasDailyReadings,
  hasSpeedReadings,
  monthlyTotals,
  peakDriveHour as peakTripHour,
  missesDriving,
  periodCounterTotal,
  periodDistanceKm,
} from '@/utils/statistics'
import { useUnits } from '@/composables/useUnits'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { EditableCardGrid, useEditMode } from '@/composables/useEditMode'
import { useStatisticsCharts } from '@/composables/useStatisticsCharts'
import { useAuxBatteryWarning } from '@/composables/useAuxBatteryWarning'
import { useReconnect } from '@/composables/useReconnect'
import ViewHeader from '@/components/ViewHeader.vue'

const { t } = useI18n()
const store = useVehicleStore()
const settings = useDashboardSettingsStore()
const uiSettings = useUiSettingsStore()
const units = useUnits()
const errorMessage = useErrorMessage()

const { editMode, cardLongPress } = useEditMode()
const loading = ref(false)
const aggregateStats = ref<VehicleAggregateStats | null>(null)
// The period's charges, for the insights that read them. Empty for a car that cannot plug in.
const chargeSessions = ref<ChargeSession[]>([])
// Where the period's trips went, the most visited first; null when that could not be asked.
const visitedPlaces = ref<VisitedPlace[] | null>(null)

// The days the page shows, from its own period: the map and the charge history keep theirs.
const period = computed(() => resolveStatsPeriod(uiSettings.statsPeriod))

const periodLabel = computed(() => formatPeriodRange(period.value))

const vin = computed(() => store.activeVin)
const status = computed(() => store.currentStatus)

// The charges of the period, or none: a car that cannot plug in has none, and the insights that read
// them are not worth a page that fails to load, so an answer that does not come is no charges.
async function fetchChargeSessions(carVin: string, fromIso: string, toIso: string | undefined) {
  if (!mayPlugIn(store.effectiveVehicleType)) return []
  try {
    // A period ending today asks up to now, so a charge still going is listed (see ChargeHistoryView).
    return await vehicleApi.chargeSessions(carVin, fromIso, toIso ?? new Date().toISOString())
  } catch {
    return []
  }
}

// One card reads these, so an answer that does not come leaves that card empty, not the page.
async function fetchVisitedPlaces(carVin: string, from: string, to: string | undefined) {
  try {
    return await visitedPlacesApi.list(carVin, { from, to })
  } catch {
    return null
  }
}

// One insight reads these as well.
async function fetchAggregateStats(carVin: string, from: string, to: string | undefined) {
  try {
    return await vehicleApi.stats(carVin, from, to)
  } catch {
    return null
  }
}

// Only the newest load counts: picking another period while one is still loading leaves two on
// their way, and the longer period's answer, the slower one, must not land on the other.
const loads = newestRequest()

async function load() {
  const isNewest = loads.start()
  loading.value = true
  try {
    await store.fetchVehicles()
    if (!vin.value) return
    const query = periodQuery(period.value)
    const [, , , , stats, sessions, places] = await Promise.all([
      store.fetchDailyStats(vin.value, query.fromDate, query.toDate),
      store.fetchTripSummaries(vin.value, query.fromIso, query.toIso),
      store.fetchStatus(vin.value),
      store.fetchConfig(vin.value),
      fetchAggregateStats(vin.value, query.fromIso, query.toIso),
      fetchChargeSessions(vin.value, query.fromIso, query.toIso),
      fetchVisitedPlaces(vin.value, query.fromIso, query.toIso),
    ])
    if (!isNewest()) return
    aggregateStats.value = stats
    chargeSessions.value = sessions
    visitedPlaces.value = places
  } finally {
    if (isNewest()) loading.value = false
  }
}

onMounted(load)
// Back from offline: the server's figures replace the saved ones.
useReconnect(load)
// By its days rather than its preset: "this month" and a custom period can be the same days.
watch(() => `${period.value.first.getTime()}-${period.value.last.getTime()}`, load)

// Trip just finished: refresh stats and trip list silently
watch(
  () => store.tripJustCompleted,
  (completed) => {
    if (completed) load()
  },
)

const vehicleType = computed(() => store.effectiveVehicleType)
const energyCounterScale = computed(() => store.energyCounterScale)
const isPhev = computed(() => vehicleType.value === 'phev')

// ── Icons ────────────────────────────────────────────────────

const INSIGHT_ICONS: Record<StatsInsightId, string> = {
  periodDistance: 'route',
  avgTripLength: 'car-side',
  periodEnergy: 'plug-circle-bolt',
  periodEfficiency: 'leaf',
  climateUsage: 'wind',
  commutePattern: 'circle-info',
  batteryVoltageTrend: 'battery-three-quarters',
  parkingLocations: 'location-dot',
  electricShare: 'leaf',
  avgSpeed: 'gauge-high',
  fullBatteryRange: 'battery-full',
  distancePerCharge: 'charging-station',
  chargeHabit: 'plug',
}

// The period's days as chart points: per day, per week or per month, by how long it is.
const grouping = computed(() => period.value.grouping)
const buckets = computed(() => bucketDays(store.dailyStats, grouping.value))

// Whether there is anything to show for the period: readings from the car, or trips.
const hasReadings = computed(() => hasDailyReadings(store.dailyStats))
const hasPeriodData = computed(() => hasReadings.value || store.tripSummaries.length > 0)

// The month table, for a period longer than a month: the last 30 days would only show the two
// halves of the months they straddle.
const months = computed(() =>
  monthlyTotals(
    store.tripSummaries,
    store.dailyStats,
    period.value.first,
    period.value.last,
    energyCounterScale.value,
  ),
)
const showMonths = computed(
  () => period.value.days > 31 && months.value.length > 1 && hasPeriodData.value,
)
// What the energy counter holds on this car, or null for a car whose type is not known yet, whose
// counter could hold either.
const monthEnergyUnit = computed(() => {
  const type = vehicleType.value
  return burnsFuel(type) || plugsIn(type) ? energyUnit(type) : null
})
const countsFuel = computed(() => monthEnergyUnit.value === 'litres')

// ── Insight computed values ───────────────────────────────────

// Unrounded: the unit formatter rounds once, in the unit it shows.
// The car's own count where it keeps one, so the distance pairs with the energy it used.
const periodDistance = computed(() => periodDistanceKm(store.dailyStats, store.tripSummaries))
const averageTripKm = computed(() => averageTripDistanceKm(store.tripSummaries))

// What the car used over the period, off its own counters: kWh out of the battery on a plug-in
// car, fuel on a hybrid. The efficiency pairs it with the distance the car counted on the same
// days, so the two describe the same driving.
const periodCounter = computed(() => periodCounterTotal(store.dailyStats, energyCounterScale.value))
const periodCounterPartial = computed(() => missesDriving(store.dailyStats))
const periodEfficiency = computed(() =>
  monthEnergyUnit.value
    ? efficiency(
        counterOverDistance(store.dailyStats, energyCounterScale.value),
        monthEnergyUnit.value,
      )
    : null,
)

const climateUsagePct = computed(() => aggregateStats.value?.climateUsagePct ?? null)

const peakDriveHour = computed(() => {
  const hour = peakTripHour(store.tripSummaries)
  return hour === null ? null : formatHour(hour)
})

const batteryVoltageTrend = computed(() => {
  const delta = batteryVoltageChange(store.dailyStats)
  return delta === null ? null : `${formatChange(delta, 2)} V`
})

const batteryVoltageDisplay = computed(() => {
  if (batteryVoltageTrend.value !== null) return batteryVoltageTrend.value
  const v = status.value?.batteryVoltage
  return v != null ? `${formatNumber(v)} V` : null
})

const avgSpeedKmh = computed(() => averageMovingSpeedKmh(store.tripSummaries))

// What the period's charges say, between each one and the next (see utils/chargeStatistics).
const pairs = computed(() => chargePairs(chargeSessions.value))
const rangeOnFullBattery = computed(() => fullBatteryRangeKm(pairs.value))
const distanceBetweenCharges = computed(() => typicalDistanceBetweenCharges(pairs.value))
const usualCharge = computed(() => chargeHabit(chargeSessions.value))

const electricShareToday = computed(() => {
  const s = status.value
  if (!s?.mileageSinceLastCharge || !s?.mileageOfTheDay || s.mileageOfTheDay === 0) return null
  // Only off the car's own counters: a distance the API worked out is itself an estimate.
  if (s.mileageSinceLastChargeCalculated === true || s.mileageOfTheDayCalculated === true)
    return null
  return Math.min(100, Math.round((s.mileageSinceLastCharge / s.mileageOfTheDay) * 100))
})

const activeChartInfo = ref<StatsChartId | null>(null)

// ── Places visited ────────────────────────────────────────────

const placesOpen = ref(false)
const visitedPeriod = computed(() => {
  const { fromIso, toIso } = periodQuery(period.value)
  return { from: fromIso, to: toIso }
})

function onInsightClick(id: StatsInsightId) {
  if (id === 'parkingLocations') placesOpen.value = true
}

// A place saved or changed gathers its visits differently, from this page or from the settings.
const commutePlaces = useCommutePlacesStore()
watch(
  () => commutePlaces.revision,
  async () => {
    const carVin = vin.value
    if (!carVin) return
    const { from, to } = visitedPeriod.value
    const places = await fetchVisitedPlaces(carVin, from, to)
    if (carVin === vin.value && from === visitedPeriod.value.from) visitedPlaces.value = places
  },
)

// ── Insight card definitions ──────────────────────────────────

interface InsightDef {
  id: StatsInsightId
  icon: string
  title: string
  description: string
  value: string | null
  unit?: string
  vehicleApplicable: boolean
  applicable: boolean
  clickable?: boolean
}

// An insight's value and unit from a metric figure, in the browser's units.
function measuredInsight(
  quantity: Quantity,
  metric: number | null,
  decimals?: number,
): Pick<InsightDef, 'value' | 'unit'> {
  const m = units.value.measure(quantity, metric, { decimals })
  return { value: m?.value ?? null, unit: units.value.symbol(quantity) }
}

// The period's energy in kWh, or a hybrid's fuel in litres (or gallons).
function periodEnergyInsight(): Pick<InsightDef, 'value' | 'unit'> {
  const counter = periodCounter.value
  const insight = countsFuel.value
    ? measuredInsight('volume', litres(counter))
    : { value: counter !== null ? formatNumber(counter, 1, true) : null, unit: t('common.kwh') }
  return { ...insight, value: approximately(insight.value, periodCounterPartial.value) }
}

const insightDefs = computed((): InsightDef[] => [
  {
    id: 'periodDistance' as StatsInsightId,
    icon: INSIGHT_ICONS.periodDistance,
    title:
      uiSettings.statsPeriod.preset === 'thisMonth' || uiSettings.statsPeriod.preset === 'lastMonth'
        ? t('statistics.insights.monthlyMileage')
        : t('statistics.insights.distanceInRange'),
    description: t('statistics.cardDesc.distanceInRange'),
    ...measuredInsight('distance', periodDistance.value),
    vehicleApplicable: true,
    applicable: hasPeriodData.value,
  },
  {
    id: 'avgTripLength' as StatsInsightId,
    icon: INSIGHT_ICONS.avgTripLength,
    title: t('statistics.insights.avgTripLength'),
    description: t('statistics.cardDesc.avgTripLength'),
    ...measuredInsight('distance', averageTripKm.value),
    vehicleApplicable: true,
    applicable: hasPeriodData.value,
  },
  {
    id: 'periodEnergy' as StatsInsightId,
    icon: countsFuel.value ? 'gas-pump' : INSIGHT_ICONS.periodEnergy,
    title: countsFuel.value
      ? t('statistics.insights.periodFuel')
      : t('statistics.insights.periodEnergy'),
    description: countsFuel.value
      ? t('statistics.cardDesc.periodFuel')
      : t('statistics.cardDesc.periodEnergy'),
    ...periodEnergyInsight(),
    vehicleApplicable: monthEnergyUnit.value !== null,
    applicable: periodCounter.value !== null,
  },
  {
    id: 'periodEfficiency' as StatsInsightId,
    icon: INSIGHT_ICONS.periodEfficiency,
    title: countsFuel.value
      ? t('statistics.insights.periodConsumption')
      : t('statistics.insights.periodEfficiency'),
    description: t('statistics.cardDesc.periodEfficiency', {
      min: units.value.format('distance', MIN_EFFICIENCY_DISTANCE_KM, { decimals: 0 }),
    }),
    ...(periodEfficiency.value
      ? measuredInsight(periodEfficiency.value.quantity, periodEfficiency.value.metric)
      : { value: null }),
    vehicleApplicable: monthEnergyUnit.value !== null,
    applicable: periodEfficiency.value !== null,
  },
  {
    id: 'climateUsage' as StatsInsightId,
    icon: INSIGHT_ICONS.climateUsage,
    title: t('statistics.insights.climateUsage'),
    description: t('statistics.cardDesc.climateUsage'),
    value: climateUsagePct.value !== null ? `${climateUsagePct.value}%` : null,
    vehicleApplicable: true,
    applicable: hasPeriodData.value,
  },
  {
    id: 'commutePattern' as StatsInsightId,
    icon: INSIGHT_ICONS.commutePattern,
    title: t('statistics.insights.commutePattern'),
    description: t('statistics.cardDesc.commutePattern'),
    value: peakDriveHour.value,
    vehicleApplicable: true,
    applicable: hasPeriodData.value,
  },
  {
    id: 'batteryVoltageTrend' as StatsInsightId,
    icon: INSIGHT_ICONS.batteryVoltageTrend,
    title: t('statistics.insights.batteryVoltageTrend'),
    description: t('statistics.cardDesc.batteryVoltageTrend'),
    value: batteryVoltageDisplay.value,
    vehicleApplicable: true,
    applicable: hasReadings.value || status.value?.batteryVoltage != null,
  },
  {
    id: 'parkingLocations' as StatsInsightId,
    icon: INSIGHT_ICONS.parkingLocations,
    title: t('statistics.insights.parkingLocations'),
    description: t('statistics.cardDesc.parkingLocations'),
    value: visitedPlaces.value?.length ? String(visitedPlaces.value.length) : null,
    vehicleApplicable: true,
    applicable: hasPeriodData.value,
    clickable: true,
  },
  {
    id: 'electricShare' as StatsInsightId,
    icon: INSIGHT_ICONS.electricShare,
    title: t('statistics.insights.electricShare'),
    description: t('statistics.cardDesc.electricShare'),
    value: electricShareToday.value !== null ? `${electricShareToday.value}%` : null,
    vehicleApplicable: isPhev.value,
    applicable: isPhev.value && status.value != null,
  },
  {
    id: 'avgSpeed' as StatsInsightId,
    icon: INSIGHT_ICONS.avgSpeed,
    title: t('statistics.insights.avgSpeed'),
    description: t('statistics.cardDesc.avgSpeed'),
    // An average earns the decimal a live speed reading does without.
    ...measuredInsight('speed', avgSpeedKmh.value, 1),
    vehicleApplicable: true,
    applicable: hasSpeedReadings(store.tripSummaries),
  },
  {
    id: 'fullBatteryRange' as StatsInsightId,
    icon: INSIGHT_ICONS.fullBatteryRange,
    title: t('statistics.insights.fullBatteryRange'),
    description: t('statistics.cardDesc.fullBatteryRange'),
    ...measuredInsight('distance', rangeOnFullBattery.value),
    // Only a BEV: a hybrid's kilometres include petrol, so they say nothing about its battery.
    vehicleApplicable: vehicleType.value === 'bev',
    applicable: vehicleType.value === 'bev' && rangeOnFullBattery.value !== null,
  },
  {
    id: 'distancePerCharge' as StatsInsightId,
    icon: INSIGHT_ICONS.distancePerCharge,
    title: t('statistics.insights.distancePerCharge'),
    description: t('statistics.cardDesc.distancePerCharge'),
    ...measuredInsight('distance', distanceBetweenCharges.value),
    vehicleApplicable: mayPlugIn(vehicleType.value),
    applicable: mayPlugIn(vehicleType.value) && distanceBetweenCharges.value !== null,
  },
  {
    id: 'chargeHabit' as StatsInsightId,
    icon: INSIGHT_ICONS.chargeHabit,
    title: t('statistics.insights.chargeHabit'),
    description: t('statistics.cardDesc.chargeHabit'),
    value: usualCharge.value
      ? `${formatNumber(usualCharge.value.startPercent, 0)}% → ${formatNumber(usualCharge.value.endPercent, 0)}%`
      : null,
    vehicleApplicable: mayPlugIn(vehicleType.value),
    applicable: mayPlugIn(vehicleType.value) && usualCharge.value !== null,
  },
])

const insightDefMap = computed(() => new Map(insightDefs.value.map((d) => [d.id, d])))

// Each insight in the user's order, with what it shows.
const insightRows = computed(() =>
  settings.statsInsights.map((item) => ({ item, def: insightDefMap.value.get(item.id)! })),
)

// ── Charts ────────────────────────────────────────────────

// The 12 V chart draws the level the low-12V notification warns below.
const auxBatteryWarning = useAuxBatteryWarning()
const chartDefs = useStatisticsCharts(
  buckets,
  grouping,
  vehicleType,
  energyCounterScale,
  auxBatteryWarning.volts,
)
const chartDefMap = computed(() => new Map(chartDefs.value.map((d) => [d.id, d])))

// Each chart in the user's order, with what it shows.
const chartRows = computed(() =>
  settings.statsCharts.map((item) => ({ item, def: chartDefMap.value.get(item.id)! })),
)

// A card on screen that a long press opens the editor from (EditLayoutButton), by the same tests
// the template shows them with. While loading the skeletons stand in for them, so the header
// button does not flash on a phone.
const cardsShown = computed(() => {
  if (loading.value) return true
  if (!status.value && !hasPeriodData.value) return false
  const shown = ({ item, def }: { item: { visible: boolean }; def: { applicable: boolean } }) =>
    item.visible && def.applicable
  return (
    insightRows.value.some(shown) ||
    (hasReadings.value && chartRows.value.some(shown)) ||
    (showMonths.value && settings.showStatsMonths)
  )
})

// ── Layout reset ──────────────────────────────────────────────

function resetStatsLayout() {
  settings.statsInsights = defaultStatsInsights()
  settings.statsCharts = defaultStatsCharts()
  settings.showStatsMonths = true
}

const skeletonInsights = computed(() =>
  settings.statsInsights.filter(
    (i) => i.visible && insightDefMap.value.get(i.id)?.vehicleApplicable !== false,
  ),
)
const skeletonChartCount = computed(
  () =>
    settings.statsCharts.filter(
      (c) => c.visible && chartDefMap.value.get(c.id)?.vehicleApplicable !== false,
    ).length || 3,
)
</script>

<template>
  <div class="view-container">
    <ViewHeader
      :title="t('nav.statistics')"
      :caption="periodLabel"
      :subtitle="t('statistics.subtitle')"
    >
      <template #actions>
        <PeriodFilterPanel
          v-model="uiSettings.statsPeriod"
          :options="STATS_PERIOD"
          :desc="t('statistics.periodDesc')"
        />
        <RouterLink
          class="btn btn-outline-secondary"
          :to="{ name: 'yearReview' }"
          :title="t('yearReview.open')"
        >
          <font-awesome-icon icon="calendar-check" /><span class="btn__label">{{
            t('yearReview.open')
          }}</span>
        </RouterLink>
        <EditLayoutButton v-model="editMode" :cards-shown="cardsShown" @reset="resetStatsLayout" />
      </template>
    </ViewHeader>

    <template v-if="loading">
      <section class="stats-insights" :aria-label="t('statistics.insightsSectionLabel')">
        <div class="status-grid">
          <SkeletonCard
            v-for="item in skeletonInsights"
            :key="item.id"
            :icon="INSIGHT_ICONS[item.id]"
          />
        </div>
      </section>
      <div class="stats-chart-grid">
        <SkeletonChart v-for="n in skeletonChartCount" :key="n" />
      </div>
    </template>

    <template v-else>
      <div
        v-if="store.dailyStatsError && !status && !hasPeriodData"
        class="empty-state text-danger"
        role="alert"
      >
        {{ errorMessage(store.dailyStatsError) }}
      </div>
      <div v-else-if="!status && !hasPeriodData && !editMode" class="empty-state">
        {{ t('dashboard.noData') }}
      </div>

      <template v-else>
        <!-- ── Insights ──────────────────────────────────── -->
        <section class="stats-insights" :aria-label="t('statistics.insightsSectionLabel')">
          <!-- Edit mode: draggable card slots -->
          <EditableCardGrid
            v-if="editMode"
            v-model="settings.statsInsights"
            class="status-grid status-grid--edit"
            :label-of="(item) => insightDefMap.get(item.id)?.title ?? ''"
            :is-shown="(item) => insightDefMap.get(item.id)?.vehicleApplicable !== false"
            @toggle-visible="(item) => (item.visible = !item.visible)"
          >
            <template #default="{ item }">
              <StatusCard
                v-if="
                  insightDefMap.get(item.id)?.applicable &&
                  insightDefMap.get(item.id)?.value !== null
                "
                :icon="insightDefMap.get(item.id)!.icon"
                :label="insightDefMap.get(item.id)!.title"
                :value="insightDefMap.get(item.id)!.value"
                :unit="insightDefMap.get(item.id)!.unit"
              />
              <div v-else class="card-slot__placeholder">
                <font-awesome-icon :icon="insightDefMap.get(item.id)?.icon ?? 'circle-info'" />
                <span>{{ insightDefMap.get(item.id)?.title }}</span>
              </div>
            </template>
          </EditableCardGrid>

          <!-- Normal mode: visible + applicable insights -->
          <div v-else class="status-grid long-press-cards" v-bind="cardLongPress">
            <template v-for="{ item, def } in insightRows" :key="item.id">
              <CardInfoWrap
                v-if="item.visible && def.applicable"
                :title="def.title"
                :description="def.description"
              >
                <StatusCard
                  :icon="def.icon"
                  :label="def.title"
                  :value="def.value"
                  :unit="def.unit"
                  :clickable="def.clickable === true"
                  @click="onInsightClick(item.id)"
                />
              </CardInfoWrap>
            </template>
          </div>
        </section>

        <!-- ── Charts ───────────────────────────────────── -->
        <template v-if="editMode || hasReadings">
          <div v-if="store.dailyStatsError" class="empty-state text-danger mt-2">
            {{ errorMessage(store.dailyStatsError) }}
          </div>

          <!-- Edit mode: draggable chart slots -->
          <EditableCardGrid
            v-if="editMode"
            v-model="settings.statsCharts"
            class="stats-chart-grid"
            slot-class="card-slot--chart"
            :label-of="(item) => chartDefMap.get(item.id)?.title ?? ''"
            :is-shown="(item) => chartDefMap.get(item.id)?.vehicleApplicable !== false"
            @toggle-visible="(item) => (item.visible = !item.visible)"
          >
            <template #default="{ item }">
              <StatsChartCard
                v-if="chartDefMap.get(item.id)?.applicable && hasReadings"
                :title="chartDefMap.get(item.id)!.title"
                :icon="chartDefMap.get(item.id)!.icon"
                :type="chartDefMap.get(item.id)!.type"
                :data="chartDefMap.get(item.id)!.data"
                :options="chartDefMap.get(item.id)!.options"
                :show-info="uiSettings.showCardInfoIcons"
                @info="activeChartInfo = item.id"
              />
              <div v-else class="card-slot__placeholder card-slot__placeholder--chart">
                <font-awesome-icon :icon="chartDefMap.get(item.id)?.icon ?? 'chart-line'" />
                <span>{{ chartDefMap.get(item.id)?.title }}</span>
              </div>
            </template>
          </EditableCardGrid>

          <!-- Normal mode: visible + applicable charts -->
          <div v-else class="stats-chart-grid long-press-cards" v-bind="cardLongPress">
            <template v-for="{ item, def } in chartRows" :key="item.id">
              <StatsChartCard
                v-if="item.visible && def.applicable"
                :title="def.title"
                :icon="def.icon"
                :type="def.type"
                :data="def.data"
                :options="def.options"
                :show-info="uiSettings.showCardInfoIcons"
                @info="activeChartInfo = item.id"
              />
            </template>
          </div>
        </template>

        <!-- ── Per month ───────────────────────────────── -->
        <!-- Edit mode: stays below the charts, so only shown or hidden -->
        <EditableCardSlot
          v-if="editMode"
          class="card-slot--large stats-months-slot"
          :label="t('statistics.months.title')"
          :visible="settings.showStatsMonths"
          :draggable="false"
          @toggle-visible="settings.showStatsMonths = !settings.showStatsMonths"
        >
          <StatsMonthTable
            v-if="settings.showStatsMonths && showMonths"
            :months="months"
            :energy-unit="monthEnergyUnit"
          />
          <div v-else class="card-slot__placeholder">
            <font-awesome-icon icon="calendar-days" />
            <span class="card-slot__placeholder-text">
              <span>{{ t('statistics.months.title') }}</span>
              <!-- Shown but not for this period: say why, or it seems to vanish on Done. -->
              <small v-if="settings.showStatsMonths" class="card-slot__placeholder-hint">
                {{ t('statistics.months.needsLongerPeriod') }}
              </small>
            </span>
          </div>
        </EditableCardSlot>

        <!-- Normal mode -->
        <div
          v-else-if="showMonths && settings.showStatsMonths"
          class="long-press-cards"
          v-bind="cardLongPress"
        >
          <StatsMonthTable :months="months" :energy-unit="monthEnergyUnit" />
        </div>

        <!-- Chart info modal -->
        <DetailModal
          :open="activeChartInfo !== null"
          :title="activeChartInfo ? chartDefMap.get(activeChartInfo)!.title : ''"
          @close="activeChartInfo = null"
        >
          <p class="card-info-desc">
            {{ activeChartInfo ? chartDefMap.get(activeChartInfo)!.description : '' }}
          </p>
        </DetailModal>

        <VisitedPlacesModal
          :open="placesOpen"
          :vin="vin"
          :period="visitedPeriod"
          :period-label="periodLabel"
          :period-places="visitedPlaces ?? []"
          @close="placesOpen = false"
        />
      </template>
    </template>
  </div>
</template>
