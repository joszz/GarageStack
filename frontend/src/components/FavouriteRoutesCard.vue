<script setup lang="ts">
import { computed, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRouter } from 'vue-router'
import { useVehicleStore } from '@/stores/vehicle'
import { useFavouriteRoutesStore } from '@/stores/favouriteRoutes'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { featuredRoute, rangeCheck, type RangeCheck } from '@/utils/favouriteRoutes'
import { formatDurationMs } from '@/utils/tripRows'
import { useUnits } from '@/composables/useUnits'
import StatusCard from './StatusCard.vue'

// The route driven most, as the dashboard's one figure: how long it usually takes, how far it is,
// and whether the range left covers it. The other routes are in the tooltip; a tap opens its runs
// in the trip log.
const { t } = useI18n()
const router = useRouter()
const vehicleStore = useVehicleStore()
const uiSettings = useUiSettingsStore()
const store = useFavouriteRoutesStore()
const units = useUnits()

watch(
  () => vehicleStore.activeVin,
  (vin) => {
    if (vin) void store.fetchRoutes(vin)
  },
  { immediate: true },
)

const route = computed(() => featuredRoute(store.routes))

const value = computed(() => {
  const seconds = route.value?.summary.typicalSeconds ?? null
  if (!route.value) return t('routes.card.none')
  return seconds === null ? '-' : formatDurationMs(seconds * 1000, t)
})

const range = computed(() =>
  route.value
    ? rangeCheck(
        route.value.summary.typicalDistanceKm,
        vehicleStore.effectiveVehicleType,
        vehicleStore.currentStatus,
      )
    : null,
)

const RANGE_VARIANTS: Record<RangeCheck, 'success' | 'warning' | 'info'> = {
  covers: 'success',
  chargeFirst: 'warning',
  needsFuel: 'info',
  refuelFirst: 'warning',
}

const distance = computed(() =>
  route.value ? units.value.format('distance', route.value.summary.typicalDistanceKm) : null,
)

// One short line, as the other cards keep theirs: whether the range covers it, or the distance
// when the range is not known.
const note = computed(() => {
  if (!route.value) return t('routes.card.add')
  return range.value ? t(`routes.card.range.${range.value}`) : (distance.value ?? undefined)
})

// The distance, then every other route with its usual time, so the tooltip answers for them too.
const subtitle = computed(() => {
  const others = store.routes
    .filter((r) => r !== route.value)
    .map((r) =>
      r.summary.typicalSeconds === null
        ? r.name
        : `${r.name}: ${formatDurationMs(r.summary.typicalSeconds * 1000, t)}`,
    )
  const own = distance.value ? t('routes.usually', { distance: distance.value }) : null
  return [own, ...others].filter(Boolean).join(' · ') || undefined
})

// The trip log, narrowed to the route's runs; without routes, the trip log to save one from.
function open() {
  if (route.value) uiSettings.tripLogRouteId = route.value.id
  void router.push({ name: 'tripLog' })
}
</script>

<template>
  <StatusCard
    icon="route"
    :label="route?.name ?? t('settings.cards.favouriteRoutes')"
    :value="value"
    :note="note"
    :subtitle="subtitle"
    :variant="range ? RANGE_VARIANTS[range] : undefined"
    clickable
    @click="open"
  />
</template>
