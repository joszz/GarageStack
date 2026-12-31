<script setup lang="ts">
import '@vueform/slider/themes/default.css'
import '@/assets/multiselect.css'
import { computed, useId } from 'vue'
import { storeToRefs } from 'pinia'
import { useI18n } from 'vue-i18n'
import Multiselect from '@vueform/multiselect'
import Slider from '@vueform/slider'
import { useMapSettingsStore } from '@/stores/settingsMap'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { FUEL_TYPES } from '@/utils/fuelTypes'
import { MULTISELECT_ARIA } from '@/utils/multiselect'
import { isSamePeriod, MAP_PERIOD } from '@/utils/period'
import ToolbarPanel from '../ToolbarPanel.vue'
import PeriodFilter from '../PeriodFilter.vue'
import FavouriteRouteFilter from '../FavouriteRouteFilter.vue'
import type { FavouriteRoute } from '@/services/favouriteRoutesApi'

// What narrows the map: the period, a favourite route's runs, and the fuel and charging filters for the POI layers. A
// filter belongs to what the car can use rather than to what is switched on right now, so these
// stay put whether or not their layer is showing; the panel would otherwise look half empty until
// the layer was found in the other one.
const props = defineProps<{
  carTakesFuel: boolean
  carTakesCharge: boolean
  /** The brands the fuel layer knows of, loaded with it. */
  fuelBrands: string[]
  brandsLoading: boolean
  /** The car's favourite routes, to draw one's runs only. */
  routes: readonly Pick<FavouriteRoute, 'id' | 'name'>[]
}>()

const { t } = useI18n()
const id = useId()
const { fuelTypeFilter, fuelBrandFilter, chargingMinPowerKw, chargingMaxPowerKw } =
  storeToRefs(useMapSettingsStore())
const { mapPeriod, mapRouteId } = storeToRefs(useUiSettingsStore())

// Fuel types are a fixed set, unlike brands, so the dropdown is built from the list itself
// rather than from whatever the loaded stations happen to advertise.
const fuelTypeOptions = computed(() =>
  FUEL_TYPES.map((type) => ({ value: type, label: t(`trips.fuelTypes.${type}`) })),
)

// Slider value: [minKw, maxKw] where max=350 means "no upper limit" (stored as 0 in settings)
const powerRangeSlider = computed({
  get: (): [number, number] => [
    chargingMinPowerKw.value,
    chargingMaxPowerKw.value === 0 ? 350 : chargingMaxPowerKw.value,
  ],
  set: (value: number[]) => {
    chargingMinPowerKw.value = value[0]!
    chargingMaxPowerKw.value = (value[1] ?? 350) >= 350 ? 0 : value[1]!
  },
})

// The slider's two handles, named for a screen reader.
const sliderOptions = computed(() => ({
  handleAttributes: [
    { 'aria-label': t('trips.chargingMinPower') },
    { 'aria-label': t('trips.chargingMaxPower') },
  ],
}))

const powerRangeLabel = computed(() => {
  const min = chargingMinPowerKw.value
  const max = chargingMaxPowerKw.value
  if (min === 0 && max === 0) return t('trips.chargingPowerAny')
  const minStr = min === 0 ? t('trips.chargingPowerAny') : `${min} kW`
  const maxStr = max === 0 ? '350+ kW' : `${max} kW`
  return `${minStr} - ${maxStr}`
})

function formatPowerTooltip(value: number): string {
  if (value === 0) return t('trips.chargingPowerAny')
  if (value >= 350) return '350+'
  return String(value)
}

// The badge on the panel's button, so the map can be read without opening it. A filter counts
// when it is narrowing something rather than merely having a value, which for the period means
// differing from the one every view starts on.
const activeCount = computed(() => {
  const active = [
    !isSamePeriod(mapPeriod.value, MAP_PERIOD.fallback),
    props.routes.some((route) => route.id === mapRouteId.value),
    props.carTakesFuel && fuelTypeFilter.value.length > 0,
    props.carTakesFuel && fuelBrandFilter.value.length > 0,
    // One row, so one count, however many of its two ends have been moved off "any".
    props.carTakesCharge && (chargingMinPowerKw.value > 0 || chargingMaxPowerKw.value > 0),
  ]
  return active.filter(Boolean).length
})
</script>

<template>
  <ToolbarPanel :count="activeCount">
    <PeriodFilter v-model="mapPeriod" :options="MAP_PERIOD" :desc="t('trips.periodDesc')" />
    <FavouriteRouteFilter
      v-model="mapRouteId"
      :routes="routes"
      :desc="t('routes.filter.mapDesc')"
    />
    <template v-if="carTakesFuel">
      <div class="poi-filter">
        <div class="poi-filter__header">
          <div class="settings-toggle__info">
            <span :id="`${id}-type`" class="settings-toggle__label">
              <font-awesome-icon icon="gas-pump" class="settings-toggle__icon" />
              {{ t('trips.fuelTypeFilter') }}
            </span>
            <span class="settings-toggle__desc">{{ t('trips.fuelTypeFilterDesc') }}</span>
          </div>
        </div>
        <Multiselect
          v-model="fuelTypeFilter"
          :options="fuelTypeOptions"
          :placeholder="t('trips.fuelTypePlaceholder')"
          :searchable="false"
          :close-on-select="false"
          :clear-on-select="false"
          mode="tags"
          :no-results-text="t('trips.fuelTypeNoMatch')"
          :aria="{ 'aria-labelledby': `${id}-type`, ...MULTISELECT_ARIA }"
          append-to="body"
        />
      </div>
      <div class="poi-filter">
        <div class="poi-filter__header">
          <div class="settings-toggle__info">
            <span :id="`${id}-brand`" class="settings-toggle__label">
              <font-awesome-icon icon="tag" class="settings-toggle__icon" />
              {{ t('trips.fuelBrandFilter') }}
            </span>
            <span class="settings-toggle__desc">{{ t('trips.fuelBrandFilterDesc') }}</span>
          </div>
        </div>
        <Multiselect
          v-model="fuelBrandFilter"
          :options="fuelBrands"
          :placeholder="t('trips.fuelBrandPlaceholder')"
          :searchable="true"
          :close-on-select="false"
          :clear-on-select="false"
          mode="tags"
          :loading="brandsLoading"
          :no-results-text="t('trips.fuelBrandNoMatch')"
          :aria="{ 'aria-labelledby': `${id}-brand`, ...MULTISELECT_ARIA }"
          :no-options-text="t('trips.fuelBrandNoneLoaded')"
          append-to="body"
        />
      </div>
    </template>
    <template v-if="carTakesCharge">
      <div class="charging-power-filter">
        <div class="charging-power-filter__header">
          <div class="settings-toggle__info">
            <span class="settings-toggle__label">
              <font-awesome-icon icon="bolt" class="settings-toggle__icon" />
              {{ t('trips.chargingPower') }}
            </span>
            <span class="settings-toggle__desc">{{ t('trips.chargingPowerDesc') }}</span>
          </div>
          <span class="charging-power-filter__range">{{ powerRangeLabel }}</span>
        </div>
        <div class="charging-power-filter__slider">
          <Slider
            v-model="powerRangeSlider"
            :min="0"
            :max="350"
            :step="10"
            :tooltips="true"
            :format="formatPowerTooltip"
            :merge="50"
            :lazy="false"
            class="charging-slider"
            :options="sliderOptions"
          />
        </div>
      </div>
    </template>
  </ToolbarPanel>
</template>
