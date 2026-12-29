<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRouter } from 'vue-router'
import { useVehicleStore } from '@/stores/vehicle'
import type { CardId } from '@/cards/registry'
import {
  cardHasData,
  cardIcon,
  hasEnergyEfficiency,
  hasFuelConsumption,
  hasFuelEconomy,
  sinceChargeWhPerKm,
} from '@/cards/registry'
import { useCardData } from '@/cards/useCardData'
import StatusCard from './StatusCard.vue'
import DoorsCard from './DoorsCard.vue'
import WindowsCard from './WindowsCard.vue'
import ClimateDetailCard from './ClimateDetailCard.vue'
import HvBatteryCard from './HvBatteryCard.vue'
import FindMyCarCard from './FindMyCarCard.vue'
import Battery12vCard from './Battery12vCard.vue'
import LightsCard from './LightsCard.vue'
import ChargingSessionCard from './ChargingSessionCard.vue'
import BatteryHeatingCard from './BatteryHeatingCard.vue'
import MaintenanceSummaryCard from './MaintenanceSummaryCard.vue'
import RdwCard from './RdwCard.vue'
import ClimateScheduleSummaryCard from './ClimateScheduleSummaryCard.vue'
import FavouriteRoutesCard from './FavouriteRoutesCard.vue'
import { approximately, formatNumber } from '@/utils/format'
import {
  chargeEndPercent,
  energyUnit,
  hvBatteryReading,
  litres,
  litresPer100Km,
  scaledCounter,
  todaysEnergyKwh,
  whPerKm,
} from '@/utils/energy'
import { evLevelVariant, fuelLevelVariant } from '@/utils/levels'
import { plugsIn } from '@/utils/vehicleType'
import { ODOMETER_FORMAT, type Measure, type MeasureOptions, type Quantity } from '@/utils/units'
import { useUnits } from '@/composables/useUnits'

const props = defineProps<{ cardId: CardId }>()

const { t } = useI18n()
const router = useRouter()
const store = useVehicleStore()
const units = useUnits()

interface SimpleCardConfig {
  id: CardId
  label: string
  value: string | number | null
  /** Only for cards with more than one presentation; otherwise the registry decides. */
  match?: boolean
  /** Only when this presentation needs a different icon than the card's registry icon. */
  icon?: string
  unit?: string
  variant?: 'success' | 'warning' | 'danger' | 'info'
}

const vin = computed(() => store.activeVin)
const status = computed(() => store.currentStatus)
const cardData = useCardData()

const vehicleType = computed(() => store.effectiveVehicleType)
const latestTrip = computed(() => store.latestTrip)
const topSpeedKmh = computed(() => latestTrip.value?.maxSpeedKmh ?? null)

// A card's value and unit, from a metric reading in the browser's units.
function measured(
  quantity: Quantity,
  metric: number | null,
  options?: MeasureOptions,
): Pick<SimpleCardConfig, 'value' | 'unit'> {
  const m: Measure | null = units.value.measure(quantity, metric, options)
  return { value: m?.value ?? null, unit: m?.unit ?? units.value.symbol(quantity) }
}

// A figure the API worked out rather than the car reported is shown with an approximate sign, so a
// calculated distance since the last charge is not taken for a measured one.
function approximate(
  card: Pick<SimpleCardConfig, 'value' | 'unit'>,
  calculated: boolean,
): Pick<SimpleCardConfig, 'value' | 'unit'> {
  return { ...card, value: approximately(card.value, calculated) }
}

// The trip being driven, or when parked the last one, which then opens on the map.
const activeTripCard = computed(() => {
  const journeyKm = status.value?.currentJourneyDistance ?? null
  const active = journeyKm !== null && journeyKm > 0
  return {
    active,
    label: active ? t('vehicle.activeTrip') : t('vehicle.lastTrip'),
    measure: units.value.measure(
      'distance',
      active ? journeyKm : (latestTrip.value?.distanceKm ?? null),
    ),
  }
})
const supportsExternalCharge = computed(() => plugsIn(vehicleType.value))
const supportsTargetSoc = computed(() => store.activeVehicle?.supportsTargetSoc ?? false)
const hasPowerTailgate = computed(() => store.activeVehicle?.hasPowerTailgate ?? false)

// A hybrid's energy counters hold fuel, not kWh, so the same telemetry field is labelled and
// scaled differently per drivetrain. See utils/energy.
const reportsFuelCounter = computed(() => energyUnit(vehicleType.value) === 'litres')

const hvBattery = computed(() => {
  const s = status.value
  if (!s) return null
  return hvBatteryReading(s, vehicleType.value, store.hvBatteryCapacityKwh)
})

// Config table for the branches that render nothing but a plain <StatusCard>. Branches that
// dispatch to a dedicated sub-component (doors, climate, hvBattery, etc.) stay in the
// v-else-if chain below since they aren't simple StatusCard-only cases. Whether a card has
// anything to show, and which icon it carries, come from the card registry; an entry only
// spells those out where one card has two presentations to choose between.
const simpleCards = computed((): SimpleCardConfig[] => {
  const s = status.value
  const ctx = cardData.value
  if (!s || !ctx) return []
  const energyTodayKwh = todaysEnergyKwh(s, ctx.todayStat, ctx.counterScale)
  const efficiencyWhPerKm = whPerKm(energyTodayKwh, s.mileageOfTheDay)
  const fuelUsedLitres = litres(s.powerUsageOfDay)
  const consumptionL100Km = litresPer100Km(s.powerUsageOfDay, s.mileageOfTheDay)
  return [
    {
      id: 'fuelLevel',
      label: t('vehicle.fuel'),
      value: s.fuelLevelPercent !== null ? Math.round(s.fuelLevelPercent) : null,
      unit: '%',
      variant: fuelLevelVariant(s.fuelLevelPercent),
    },
    {
      id: 'fuelRange',
      label: t('vehicle.range'),
      ...measured('distance', s.fuelRangeKm, { decimals: 0 }),
    },
    {
      id: 'evBattery',
      label: t('vehicle.evSoc'),
      value: s.evSocPercent !== null ? Math.round(s.evSocPercent) : null,
      unit: '%',
      variant: evLevelVariant(s.evSocPercent),
    },
    {
      id: 'electricRange',
      label: t('vehicle.electricRange'),
      ...approximate(
        measured('distance', s.electricRangeKm, { decimals: 0 }),
        s.electricRangeEstimated === true,
      ),
    },
    {
      id: 'charging',
      label: t('vehicle.charging'),
      value: s.isCharging ? t('vehicle.chargingYes') : t('vehicle.chargingNo'),
      variant: s.isCharging ? 'info' : undefined,
    },
    {
      id: 'odometer',
      label: t('vehicle.odometer'),
      ...measured('distance', s.odometerKm, ODOMETER_FORMAT),
    },
    {
      id: 'sunRoof',
      label: t('settings.cards.sunRoof'),
      value: s.sunRoofOpen ? t('common.open') : t('common.closed'),
      variant: s.sunRoofOpen ? 'warning' : 'success',
    },
    {
      id: 'efficiencyDistance',
      label: t('vehicle.efficiency.todayDistance'),
      ...approximate(measured('distance', s.mileageOfTheDay), s.mileageOfTheDayCalculated === true),
    },
    // efficiencyEnergy - kWh through the traction battery on a plug-in car
    {
      id: 'efficiencyEnergy',
      match: !reportsFuelCounter.value && energyTodayKwh !== null,
      label: t('vehicle.efficiency.todayEnergy'),
      ...approximate(
        {
          value: energyTodayKwh !== null ? formatNumber(energyTodayKwh) : null,
          unit: t('common.kwh'),
        },
        s.powerUsageOfDayCalculated === true,
      ),
    },
    // efficiencyEnergy - litres burned on a hybrid, whose counter reports fuel
    {
      id: 'efficiencyEnergy',
      match: reportsFuelCounter.value && fuelUsedLitres !== null,
      icon: 'gas-pump',
      label: t('vehicle.efficiency.todayFuel'),
      ...measured('volume', fuelUsedLitres),
    },
    {
      id: 'efficiencyCharge',
      label: t('vehicle.efficiency.sinceCharge'),
      ...approximate(
        measured('distance', s.mileageSinceLastCharge),
        s.mileageSinceLastChargeCalculated === true,
      ),
    },
    {
      id: 'efficiencySinceCharge',
      label: t('vehicle.efficiency.efficiencySinceCharge'),
      ...approximate(
        measured('energyPerDistance', sinceChargeWhPerKm(s, ctx.vehicleType, ctx.counterScale)),
        s.powerUsageSinceLastChargeCalculated === true,
      ),
    },
    // efficiencyRatio - measured fuel consumption on a hybrid, which beats the estimate below
    {
      id: 'efficiencyRatio',
      match: hasFuelConsumption(ctx),
      label: t('vehicle.efficiency.consumption'),
      ...approximate(
        measured('fuelConsumption', consumptionL100Km),
        s.mileageOfTheDayCalculated === true,
      ),
    },
    // efficiencyRatio - energy per distance when driving data is available
    {
      id: 'efficiencyRatio',
      match: hasEnergyEfficiency(ctx),
      label: t('vehicle.efficiency.efficiency'),
      ...approximate(
        measured('energyPerDistance', efficiencyWhPerKm),
        s.powerUsageOfDayCalculated === true || s.mileageOfTheDayCalculated === true,
      ),
    },
    // efficiencyRatio - fuel economy estimate for HEV/PHEV from range computer: the distance
    // one percent of the tank is good for
    {
      id: 'efficiencyRatio',
      match: hasFuelEconomy(ctx),
      icon: 'gas-pump',
      label: t('vehicle.efficiency.fuelEconomy'),
      ...measured(
        'distancePerPercent',
        s.fuelRangeKm !== null && s.fuelLevelPercent !== null
          ? s.fuelRangeKm / s.fuelLevelPercent
          : null,
      ),
    },
    {
      id: 'speed',
      label: t('vehicle.speed'),
      ...measured('speed', s.speed),
    },
    {
      id: 'remainingCharge',
      label: t('vehicle.remainingCharge'),
      value: s.remainingChargingTime,
      unit: t('common.min'),
      variant: 'info',
    },
    {
      id: 'topSpeed',
      label: t('vehicle.topSpeed'),
      ...measured('speed', topSpeedKmh.value),
    },
  ]
})

// At most one entry renders for a given cardId (efficiencyRatio has three candidate entries, so
// the first match wins, as the original v-else-if chain did). An entry without its own match
// falls back to the registry: if the card is on screen at all, its data is there.
const activeSimpleCard = computed(() => {
  const ctx = cardData.value
  if (!ctx) return null
  const entry = simpleCards.value.find(
    (c) => c.id === props.cardId && (c.match ?? cardHasData(c.id, ctx)),
  )
  return entry ? { ...entry, icon: entry.icon ?? cardIcon(entry.id) } : null
})
</script>

<template>
  <template v-if="status">
    <!-- simple StatusCard-only cards, driven by the simpleCards config table -->
    <StatusCard
      v-if="activeSimpleCard"
      :icon="activeSimpleCard.icon"
      :label="activeSimpleCard.label"
      :value="activeSimpleCard.value"
      :unit="activeSimpleCard.unit"
      :variant="activeSimpleCard.variant"
    />

    <!-- doors -->
    <DoorsCard
      v-else-if="cardId === 'doors'"
      :vin="vin"
      :is-locked="status.isLocked"
      :driver-door-open="status.driverDoorOpen"
      :passenger-door-open="status.passengerDoorOpen"
      :rear-left-door-open="status.rearLeftDoorOpen"
      :rear-right-door-open="status.rearRightDoorOpen"
      :bonnet-open="status.bonnetOpen"
      :trunk-open="status.trunkOpen"
      :has-power-tailgate="hasPowerTailgate"
    />

    <!-- windows -->
    <WindowsCard
      v-else-if="cardId === 'windows'"
      :driver-window-open="status.driverWindowOpen"
      :passenger-window-open="status.passengerWindowOpen"
      :rear-left-window-open="status.rearLeftWindowOpen"
      :rear-right-window-open="status.rearRightWindowOpen"
    />

    <!-- climate -->
    <ClimateDetailCard
      v-else-if="cardId === 'climate'"
      :vin="vin"
      :climate-on="status.climateOn"
      :climate-mode="status.climateMode"
      :remote-temperature="status.remoteTemperature"
      :interior-temperature="status.interiorTemperature"
      :exterior-temperature="status.exteriorTemperature"
      :exterior-unmeasured="status.exteriorTemperatureUnmeasured"
      :heated-seat-front-left="status.heatedSeatFrontLeft"
      :heated-seat-front-right="status.heatedSeatFrontRight"
      :rear-window-defroster="status.rearWindowDefroster"
      :steering-wheel-heating="status.steeringWheelHeating"
    />

    <!-- hvBattery -->
    <HvBatteryCard
      v-else-if="cardId === 'hvBattery' && hvBattery"
      :vin="vin"
      :soc-percent="hvBattery.socPercent"
      :stored-kwh="hvBattery.storedKwh"
      :capacity-kwh="hvBattery.capacityKwh"
      :hv-voltage="status.hvVoltage"
      :hv-current="status.hvCurrent"
      :hv-power="status.hvPower"
      :hv-battery-active="status.hvBatteryActive"
      :charger-connected="supportsExternalCharge ? status.chargerConnected : null"
      :power-usage-since-last-charge="
        supportsExternalCharge
          ? scaledCounter(status.powerUsageSinceLastCharge, store.energyCounterScale)
          : null
      "
      :power-usage-calculated="status.powerUsageSinceLastChargeCalculated === true"
      :soc-target-percent="supportsExternalCharge ? status.socTargetPercent : null"
      :charge-current-limit="supportsExternalCharge ? status.chargeCurrentLimit : null"
      :can-set-charge-limit="supportsExternalCharge"
      :can-set-charge-target="supportsExternalCharge && supportsTargetSoc"
    />

    <!-- battery12v: opens where the 12 V battery rested over the last month -->
    <Battery12vCard v-else-if="cardId === 'battery12v'" :voltage="status.batteryVoltage" />

    <!-- findMyCar -->
    <FindMyCarCard v-else-if="cardId === 'findMyCar'" :vin="vin" />

    <!-- lights -->
    <LightsCard
      v-else-if="cardId === 'lights'"
      :main-beam="status.lightsMainBeam"
      :dipped-beam="status.lightsDippedBeam"
      :side="status.lightsSide"
    />

    <!-- activeTrip -->
    <StatusCard
      v-else-if="cardId === 'activeTrip'"
      icon="location-arrow"
      :label="activeTripCard.label"
      :value="activeTripCard.measure?.value ?? t('vehicle.noTrips')"
      :unit="activeTripCard.measure?.unit"
      :variant="activeTripCard.active ? 'info' : undefined"
      :clickable="!activeTripCard.active && latestTrip !== null"
      @click="router.push({ name: 'map', query: { selectLatest: '1' } })"
    />

    <!-- chargingSession -->
    <ChargingSessionCard
      v-else-if="cardId === 'chargingSession' && supportsExternalCharge"
      :vin="vin"
      :is-charging="status.isCharging"
      :charger-connected="status.chargerConnected"
      :charging-type="status.chargingType"
      :charging-cable-lock="status.chargingCableLock"
      :obc-power-single-phase="status.obcPowerSinglePhase"
      :obc-power-three-phase="status.obcPowerThreePhase"
      :hv-power="status.hvPower"
      :remaining-charging-time="status.remainingChargingTime"
      :bms-charge-status="status.bmsChargeStatus"
      :last-charge-end-percent="chargeEndPercent(status)"
      :charging-last-start-at="status.chargingLastStartAt"
      :charging-last-end-at="status.chargingLastEndAt"
      :charging-schedule-mode="status.chargingScheduleMode"
      :charging-schedule-start-time="status.chargingScheduleStartTime"
      :charging-schedule-end-time="status.chargingScheduleEndTime"
      :can-charge-until-target="supportsTargetSoc"
    />

    <!-- batteryHeating -->
    <BatteryHeatingCard
      v-else-if="cardId === 'batteryHeating' && supportsExternalCharge"
      :vin="vin"
      :battery-heating="status.batteryHeating"
      :schedule-mode="status.batteryHeatingScheduleMode"
      :schedule-start-time="status.batteryHeatingScheduleStartTime"
    />

    <!-- maintenance -->
    <MaintenanceSummaryCard v-else-if="cardId === 'maintenance'" />

    <!-- the Dutch registration (RDW) -->
    <RdwCard v-else-if="cardId === 'rdw'" />
    <ClimateScheduleSummaryCard v-else-if="cardId === 'climateSchedule'" />
    <FavouriteRoutesCard v-else-if="cardId === 'favouriteRoutes'" />
  </template>
</template>
