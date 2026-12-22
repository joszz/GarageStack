<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { currentMonthPeriod, isSamePeriod, type TripLogPeriod } from '@/utils/tripLog'
import ToolbarPanel from './ToolbarPanel.vue'
import SettingsToggle from './SettingsToggle.vue'
import TripLogPeriodFields from './TripLogPeriodFields.vue'
import FavouriteRouteFilter from './FavouriteRouteFilter.vue'
import type { FavouriteRoute } from '@/services/favouriteRoutesApi'
import type { VehicleDriver } from '@/services/driversApi'
import type { DriverFilter } from '@/utils/drivers'

// What narrows the trip log, behind the header's filters button as on the map and statistics:
// the month or year it covers, whether the hidden trips are listed too, whether only the starred
// ones are, which favourite route's runs, and who drove.
const period = defineModel<TripLogPeriod>('period', { required: true })
const showHidden = defineModel<boolean>('showHidden', { required: true })
const onlyFavourites = defineModel<boolean>('onlyFavourites', { required: true })
const routeId = defineModel<number | null>('routeId', { required: true })
const driver = defineModel<DriverFilter>('driver', { required: true })

const props = defineProps<{
  /** How many trips in the period are hidden; the switch is left out while there are none. */
  hiddenCount: number
  /**
   * How many trips in the period are starred. The switch is left out while there are none,
   * unless it is on, so it can still be switched off once the last star is gone.
   */
  favouriteCount: number
  /** The car's favourite routes, to list one's runs only. */
  routes: readonly Pick<FavouriteRoute, 'id' | 'name'>[]
  /** The car's drivers, to list one's trips only; the row is left out while there are none. */
  drivers: readonly Pick<VehicleDriver, 'id' | 'name'>[]
}>()

const { t } = useI18n()

// A select holds strings: '' for every trip, 'unknown' for those nobody is known to have driven.
const driverValue = computed({
  get: () => (driver.value === null ? '' : String(driver.value)),
  set: (picked: string) => {
    driver.value = picked === '' ? null : picked === 'unknown' ? 'unknown' : Number(picked)
  },
})

// The badge on the button: the period counts once it is not the month the page opens on.
const activeCount = computed(() => {
  const active = [
    !isSamePeriod(period.value, currentMonthPeriod()),
    showHidden.value && props.hiddenCount > 0,
    onlyFavourites.value,
    props.routes.some((route) => route.id === routeId.value),
    driver.value !== null,
  ]
  return active.filter(Boolean).length
})
</script>

<template>
  <ToolbarPanel :count="activeCount">
    <SettingsToggle
      class="settings-toggle--stacked"
      :label="t('tripLog.filter.period')"
      :desc="t('tripLog.filter.periodDesc')"
      icon="calendar-check"
    >
      <template #control>
        <TripLogPeriodFields v-model="period" />
      </template>
    </SettingsToggle>
    <SettingsToggle
      v-if="hiddenCount > 0"
      v-model="showHidden"
      :label="t('tripLog.showHidden', hiddenCount)"
      :desc="t('tripLog.filter.hiddenDesc')"
      icon="eye-slash"
    />
    <SettingsToggle
      v-if="favouriteCount > 0 || onlyFavourites"
      v-model="onlyFavourites"
      :label="t('tripLog.onlyFavourites', favouriteCount)"
      :desc="t('tripLog.filter.favouritesDesc')"
      icon="star"
    />
    <FavouriteRouteFilter
      v-model="routeId"
      :routes="routes"
      :desc="t('routes.filter.tripLogDesc')"
    />
    <SettingsToggle
      v-if="drivers.length > 0 || driver !== null"
      class="settings-toggle--stacked"
      :label="t('tripLog.filter.driver')"
      :desc="t('tripLog.filter.driverDesc')"
      icon="user"
    >
      <template #control>
        <select v-model="driverValue" class="form-select" :aria-label="t('tripLog.filter.driver')">
          <option value="">{{ t('tripLog.filter.anyDriver') }}</option>
          <option v-for="option in drivers" :key="option.id" :value="String(option.id)">
            {{ option.name }}
          </option>
          <option value="unknown">{{ t('tripLog.filter.unknownDriver') }}</option>
        </select>
      </template>
    </SettingsToggle>
  </ToolbarPanel>
</template>
