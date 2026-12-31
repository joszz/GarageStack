<script setup lang="ts">
import '@/assets/carDiagram.css'
import { useI18n } from 'vue-i18n'
import { computed, nextTick, ref, shallowRef } from 'vue'
import CarDrawing from './CarDrawing.vue'
import CardInfoWrap from './CardInfoWrap.vue'
import CarLightBeams from './carDiagram/CarLightBeams.vue'
import ChargeOverlay from './carDiagram/ChargeOverlay.vue'
import LevelBadge from './carDiagram/LevelBadge.vue'
import SpeedGauge from './carDiagram/SpeedGauge.vue'
import TemperatureReadouts from './carDiagram/TemperatureReadouts.vue'
import TyreIndicators from './carDiagram/TyreIndicators.vue'
import TyreLabels from './carDiagram/TyreLabels.vue'
import { CAR_DRAWINGS, type CarOpening } from '@/assets/cars'
import type { ChargingNow } from '@/composables/useChargingNow'
import type { LevelKind } from '@/composables/useStatisticsCharts'
import { useTyrePressureThresholds } from '@/composables/useTyrePressureThresholds'
import { useUnits } from '@/composables/useUnits'
import { useDashboardSettingsStore } from '@/stores/settingsDashboard'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { evLevelVariant, fuelLevelVariant, type LevelVariant } from '@/utils/levels'
import { FREEZING_C } from '@/utils/temperature'

const { t } = useI18n()
const tyreThresholds = useTyrePressureThresholds()
const units = useUnits()
const settings = useUiSettingsStore()
const dashboardSettings = useDashboardSettingsStore()

// Tapping a tyre's pressure opens its history, and so does tapping a temperature, or the fuel or
// battery level.
// The level stays set after closing, so the dialog keeps its title while it fades out.
const tyreHistoryOpen = ref(false)
const temperatureHistoryOpen = ref(false)
const levelHistoryOpen = ref(false)
const levelHistory = ref<LevelKind>('fuel')

// The dialogs chart with Chart.js, which is as large as the rest of the dashboard together, so
// each is fetched on its first tap rather than with the page. It is mounted closed and opened on
// the next tick: a dialog mounted already open would skip its fade-in and the fetch its watcher
// starts when it opens.
const TyreHistoryModal = shallowRef<typeof import('./TyreHistoryModal.vue').default | null>(null)
const TemperatureHistoryModal = shallowRef<
  typeof import('./TemperatureHistoryModal.vue').default | null
>(null)
const LevelHistoryModal = shallowRef<typeof import('./LevelHistoryModal.vue').default | null>(null)

async function openTyreHistory() {
  TyreHistoryModal.value ??= (await import('./TyreHistoryModal.vue')).default
  await nextTick()
  tyreHistoryOpen.value = true
}

async function openTemperatureHistory() {
  TemperatureHistoryModal.value ??= (await import('./TemperatureHistoryModal.vue')).default
  await nextTick()
  temperatureHistoryOpen.value = true
}

async function openLevelHistory(level: LevelKind) {
  LevelHistoryModal.value ??= (await import('./LevelHistoryModal.vue')).default
  levelHistory.value = level
  await nextTick()
  levelHistoryOpen.value = true
}

const props = defineProps<{
  frontLeft: number | null
  frontRight: number | null
  rearLeft: number | null
  rearRight: number | null
  driverDoorOpen?: boolean | null
  passengerDoorOpen?: boolean | null
  rearLeftDoorOpen?: boolean | null
  rearRightDoorOpen?: boolean | null
  trunkOpen?: boolean | null
  bonnetOpen?: boolean | null
  sunroofOpen?: boolean | null
  driverWindowOpen?: boolean | null
  passengerWindowOpen?: boolean | null
  rearLeftWindowOpen?: boolean | null
  rearRightWindowOpen?: boolean | null
  lightsMainBeam?: boolean | null
  lightsDippedBeam?: boolean | null
  lightsSide?: boolean | null
  evSocPercent?: number | null
  fuelLevelPercent?: number | null
  chargerConnected?: boolean | null
  isCharging?: boolean | null
  speed?: number | null
  interiorTemperature?: number | null
  exteriorTemperature?: number | null
  /** The car sent an outside temperature it did not measure. */
  exteriorUnmeasured?: boolean
  /** The charge at the cable, for the charge ring and its words above the car. Null hides them. */
  charge?: ChargingNow | null
}>()

const tyrePressures = computed(() => ({
  frontLeft: props.frontLeft,
  frontRight: props.frontRight,
  rearLeft: props.rearLeft,
  rearRight: props.rearRight,
}))

// The colour bands, in the pressure unit this browser shows: the thresholds themselves are
// configured in bar, which is what the car reports.
const tyreLegendParams = computed(() => {
  const u = units.value
  const value = (bar: number) => u.measure('pressure', bar)!.value
  return {
    low: value(tyreThresholds.value.lowBar),
    good: value(tyreThresholds.value.goodBar),
    high: value(tyreThresholds.value.highBar),
    unit: u.symbol('pressure'),
  }
})

const freezingPoint = computed(() => units.value.format('temperature', FREEZING_C, { decimals: 0 }))

// What stands open on the car, each by what to call it.
const openParts = computed(() => {
  const parts: [CarOpening, boolean | null | undefined, string][] = [
    ['bonnet', props.bonnetOpen, 'vehicle.doors_detail.bonnet'],
    ['doorFl', props.driverDoorOpen, 'vehicle.doors_detail.driver'],
    ['doorFr', props.passengerDoorOpen, 'vehicle.doors_detail.passenger'],
    ['doorRl', props.rearLeftDoorOpen, 'vehicle.doors_detail.rearLeft'],
    ['doorRr', props.rearRightDoorOpen, 'vehicle.doors_detail.rearRight'],
    ['boot', props.trunkOpen, 'vehicle.doors_detail.boot'],
    ['sunroof', props.sunroofOpen, 'settings.cards.sunRoof'],
    ['windowFl', props.driverWindowOpen, 'vehicle.windows_detail.driver'],
    ['windowFr', props.passengerWindowOpen, 'vehicle.windows_detail.passenger'],
    ['windowRl', props.rearLeftWindowOpen, 'vehicle.windows_detail.rearLeft'],
    ['windowRr', props.rearRightWindowOpen, 'vehicle.windows_detail.rearRight'],
  ]
  const open = parts.filter(([, isOpen]) => isOpen).map(([id, , title]) => [id, t(title)] as const)
  return Object.fromEntries(open) as Partial<Record<CarOpening, string>>
})

// The chosen drawing need not be of the user's own car: one that has no such part, as the two-door
// Cyberster has no rear doors, gets a badge there instead, so nothing open goes unseen.
const openBadges = computed(() => {
  const { openings } = CAR_DRAWINGS[settings.carModel]
  return Object.entries(openParts.value).filter(([id]) => !(id in openings))
})

const hasLights = computed(() => props.lightsMainBeam || props.lightsDippedBeam || props.lightsSide)

// A level to show on the diagram, or null when the car reports none. The same bands as the
// dashboard's fuel and battery cards, so both colour a level alike.
function level(
  percent: number | null | undefined,
  variantOf: (pct: number | null) => LevelVariant | undefined,
): { percent: number; variant: LevelVariant } | null {
  const variant = variantOf(percent ?? null)
  return percent != null && variant ? { percent, variant } : null
}

const fuelLevel = computed(() => level(props.fuelLevelPercent, fuelLevelVariant))
const batteryLevel = computed(() => level(props.evSocPercent, evLevelVariant))

const isMoving = computed(() => (props.speed ?? 0) > 0)

// The colour of the cable, the battery's ring and the charge ring: green while charging, the primary
// colour once done, amber while plugged in and waiting. Without the charge's state (edit mode),
// charging or not, as the car reports it.
const chargeTone = computed(
  () => props.charge?.state ?? (props.isCharging ? 'charging' : 'complete'),
)
// The target follows the level only while there is still some way to go to it.
const batteryTarget = computed(() => {
  const c = props.charge
  if (!c || c.state === 'complete' || c.targetPercent === null || c.socPercent === null) return null
  return Math.round(c.socPercent) < Math.round(c.targetPercent) ? c.targetPercent : null
})

const roadAnimDuration = computed(() => {
  const s = props.speed ?? 0
  if (s <= 0) return '2s'
  return `${Math.max(0.1, Math.min(2, 30 / s)).toFixed(2)}s`
})

const motionBlurAmount = computed(() => {
  const s = props.speed ?? 0
  if (s <= 100) return 0
  return Math.min(10, (s - 100) / 5)
})
</script>

<template>
  <CardInfoWrap :title="t('vehicle.overview')">
    <template #info>
      <div class="card-info-sections">
        <div class="card-info-section">
          <p class="card-info-section__title">
            <font-awesome-icon icon="circle" class="tyre-legend-dot tyre-legend-dot--ok" />
            <font-awesome-icon icon="circle" class="tyre-legend-dot tyre-legend-dot--warning" />
            <font-awesome-icon icon="circle" class="tyre-legend-dot tyre-legend-dot--danger" />
            {{ t('vehicle.diagram.infoTyreTitle') }}
          </p>
          <p class="card-info-desc">
            {{ t('vehicle.diagram.infoTyreDesc', tyreLegendParams) }}
          </p>
        </div>
        <div class="card-info-section">
          <p class="card-info-section__title">
            <font-awesome-icon icon="door-open" />
            {{ t('vehicle.diagram.infoDoorsTitle') }}
          </p>
          <p class="card-info-desc">{{ t('vehicle.diagram.infoDoorsDesc') }}</p>
        </div>
        <div class="card-info-section">
          <p class="card-info-section__title">
            <font-awesome-icon icon="lightbulb" />
            {{ t('vehicle.diagram.infoLightsTitle') }}
          </p>
          <p class="card-info-desc">{{ t('vehicle.diagram.infoLightsDesc') }}</p>
        </div>
        <div class="card-info-section">
          <p class="card-info-section__title">
            <font-awesome-icon icon="gas-pump" />
            {{ t('vehicle.diagram.infoLevelTitle') }}
          </p>
          <p class="card-info-desc">{{ t('vehicle.diagram.infoLevelDesc') }}</p>
        </div>
        <div v-if="dashboardSettings.showTemperatures" class="card-info-section">
          <p class="card-info-section__title">
            <font-awesome-icon icon="thermometer-half" />
            {{ t('vehicle.diagram.infoTemperatureTitle') }}
          </p>
          <p class="card-info-desc">
            {{ t('vehicle.diagram.infoTemperatureDesc', { freezing: freezingPoint }) }}
          </p>
        </div>
        <div class="card-info-section">
          <p class="card-info-section__title">
            <font-awesome-icon icon="plug" />
            {{ t('vehicle.diagram.infoChargingTitle') }}
          </p>
          <p class="card-info-desc">{{ t('vehicle.diagram.infoChargingDesc') }}</p>
        </div>
      </div>
    </template>
    <div class="tyre-diagram">
      <p class="card-title">
        <font-awesome-icon icon="car-side" />
        {{ t('vehicle.overview') }}
      </p>

      <div class="tyre-diagram__wrap">
        <div
          class="tyre-car-wrap"
          :class="[`tyre-car-wrap--charge-${chargeTone}`, { 'tyre-car-wrap--moving': isMoving }]"
        >
          <!--
          ViewBox: -40 0 420 480  (widened by 40 px each side; car stays at x=170 = 50%)
          Car: nested SVG of the chosen drawing (assets/cars), whose box of 108 by 208 is
            placed at x=105 y=115 width=130 height=250 in parent coords.
          Car body parent coords: x≈119–222 y≈118–362; center x=170.
          Dots at outer side of each wheel: x=110 and x=230, at the drawing's own axles
          Labels at (~20° from horizontal):  FL→(72,131) FR→(268,131) RL→(72,341) RR→(268,341)
          CSS % = (svg_x + 40) / 420: FL/RL=26.7%  FR/RR=73.3%
          Side light cones: left x=72–118 y=137–147 / right x=222–268 y=137–147
          Badges for open parts the drawing does not have: see .car-badge--* CSS classes
        -->
          <svg
            viewBox="-40 0 420 480"
            xmlns="http://www.w3.org/2000/svg"
            class="tyre-diagram__svg"
            role="img"
            :aria-label="t('vehicle.diagramLabel')"
          >
            <defs>
              <!-- Motion blur above 100 km/h: ghost is shifted toward the rear (downward)
                   and blurred, then the sharp original is composited on top so the
                   blur trails behind the car rather than spreading symmetrically. -->
              <filter id="motion-blur" x="-5%" y="-5%" width="110%" height="160%">
                <feOffset in="SourceGraphic" :dy="motionBlurAmount * 2" result="shifted" />
                <feGaussianBlur
                  in="shifted"
                  :stdDeviation="`0 ${motionBlurAmount}`"
                  result="blurred"
                />
                <feMerge>
                  <feMergeNode in="blurred" />
                  <feMergeNode in="SourceGraphic" />
                </feMerge>
              </filter>
              <!-- A soft shadow under the car, so a pale paint (white, silver) stands off the
                   white card and a dark one off the road. -->
              <filter id="car-shadow" x="-20%" y="-10%" width="140%" height="120%">
                <feDropShadow dx="0" dy="4" stdDeviation="5" class="car-shadow" />
              </filter>
              <!-- The road fades out at the top and bottom instead of ending on a hard edge. -->
              <linearGradient id="road-fade-grad" x1="0" y1="0" x2="0" y2="1">
                <stop offset="0" stop-color="#fff" stop-opacity="0" />
                <stop offset="0.14" stop-color="#fff" />
                <stop offset="0.86" stop-color="#fff" />
                <stop offset="1" stop-color="#fff" stop-opacity="0" />
              </linearGradient>
              <mask id="road-fade" maskContentUnits="userSpaceOnUse">
                <rect x="-40" y="0" width="420" height="480" fill="url(#road-fade-grad)" />
              </mask>
            </defs>

            <!-- Road animation: visible only while driving (speed > 0).
                 ViewBox is -40 0 420 480. 3 equal lanes of 140 px each.
                 Left lane: x=-40–100. Center lane: x=100–240 (car body x≈119–222, ~20 px margin).
                 Right lane: x=240–380. Edges at x=-30 and x=370. -->
            <g v-if="isMoving" mask="url(#road-fade)">
              <rect x="-40" y="0" width="420" height="480" class="road-surface" />
              <line x1="-30" y1="0" x2="-30" y2="480" class="road-edge" />
              <line x1="370" y1="0" x2="370" y2="480" class="road-edge" />
              <line
                x1="100"
                y1="0"
                x2="100"
                y2="480"
                class="road-center-dash"
                :style="{ animationDuration: roadAnimDuration }"
              />
              <line
                x1="240"
                y1="0"
                x2="240"
                y2="480"
                class="road-center-dash"
                :style="{ animationDuration: roadAnimDuration }"
              />
            </g>

            <!-- Light beams drawn behind the car, which masks where they start. -->
            <CarLightBeams
              v-if="hasLights"
              :main-beam="!!lightsMainBeam"
              :dipped-beam="!!lightsDippedBeam"
            />

            <!-- The car (top-view) -->
            <g filter="url(#car-shadow)" class="tyre-diagram__car">
              <g :filter="motionBlurAmount > 0 ? 'url(#motion-blur)' : undefined">
                <CarDrawing
                  :model="settings.carModel"
                  :open="openParts"
                  x="105"
                  y="115"
                  width="130"
                  height="250"
                />
              </g>
            </g>

            <!-- Charging cable: rear bumper → charger off-screen below.
                 Path direction is bottom→top so dashoffset animation flows toward the car. -->
            <g
              v-if="chargerConnected || isCharging"
              class="charge-group"
              :class="{ 'charge-group--active': isCharging }"
            >
              <title>
                {{ isCharging ? t('vehicle.chargingYes') : t('vehicle.hvBattery.pluggedIn') }}
              </title>
              <circle cx="170" cy="367" r="16" class="charge-entry-glow" />
              <rect x="162" y="362" width="16" height="8" rx="2" class="charge-socket" />
              <!-- Cable enters the battery badge from below; endpoint inside badge so nothing shows under it -->
              <path d="M 170,440 L 170,370" class="charge-cable" />
            </g>

            <TyreIndicators
              :pressures="tyrePressures"
              :axles="CAR_DRAWINGS[settings.carModel].axles"
            />
          </svg>

          <TyreLabels :pressures="tyrePressures" @select="openTyreHistory" />

          <TemperatureReadouts
            v-if="dashboardSettings.showTemperatures"
            :interior="interiorTemperature ?? null"
            :exterior="exteriorTemperature ?? null"
            :exterior-unmeasured="exteriorUnmeasured"
            @select="openTemperatureHistory"
          />

          <!-- Open parts the drawing does not have, each where it would be -->
          <div
            v-for="[id, title] in openBadges"
            :key="id"
            class="car-badge"
            :class="`car-badge--${id}`"
            :title="title"
          >
            <font-awesome-icon icon="lock-open" />
          </div>

          <!-- Fuel level (front) -->
          <LevelBadge
            v-if="fuelLevel"
            class="diagram-level--fuel"
            icon="gas-pump"
            :label="t('vehicle.fuel')"
            :percent="fuelLevel.percent"
            :variant="fuelLevel.variant"
            @select="openLevelHistory('fuel')"
          />

          <!-- EV battery (rear) -->
          <LevelBadge
            v-if="batteryLevel"
            class="diagram-level--battery"
            :class="{
              'diagram-level--charging': isCharging,
              'diagram-level--connected': chargerConnected && !isCharging,
            }"
            icon="bolt"
            :label="t('vehicle.evSoc')"
            :percent="batteryLevel.percent"
            :variant="batteryLevel.variant"
            :target="batteryTarget"
            @select="openLevelHistory('battery')"
          />

          <SpeedGauge v-if="isMoving" :speed-kmh="speed ?? 0" />
          <ChargeOverlay v-else-if="charge" :charge="charge" />
        </div>
      </div>
    </div>
    <component
      :is="TyreHistoryModal"
      v-if="TyreHistoryModal"
      :open="tyreHistoryOpen"
      @close="tyreHistoryOpen = false"
    />
    <component
      :is="TemperatureHistoryModal"
      v-if="TemperatureHistoryModal"
      :open="temperatureHistoryOpen"
      @close="temperatureHistoryOpen = false"
    />
    <component
      :is="LevelHistoryModal"
      v-if="LevelHistoryModal"
      :open="levelHistoryOpen"
      :level="levelHistory"
      @close="levelHistoryOpen = false"
    />
  </CardInfoWrap>
</template>
