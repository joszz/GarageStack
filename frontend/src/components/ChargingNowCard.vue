<script setup lang="ts">
import '@/assets/chargingNow.css'
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { useVehicleStore } from '@/stores/vehicle'
import { useNow } from '@/composables/useNow'
import { useUnits } from '@/composables/useUnits'
import { chargeGained, measureText } from '@/composables/useChargeSession'
import { useOngoingChargeSession } from '@/composables/useOngoingChargeSession'
import type { ChargeEnergyContext } from '@/utils/chargeSessions'
import { chargeKindNow, clampPercent, readyAt } from '@/utils/chargingNow'
import { chargerPowerKw, hvBatteryReading } from '@/utils/energy'
import { approximately, formatNumber, formatTime } from '@/utils/format'
import { formatDurationMs } from '@/utils/tripRows'
import StatusBadge from './StatusBadge.vue'
import DetailModal from './DetailModal.vue'
import ChargingNowDetails from './ChargingNowDetails.vue'

interface Stat {
  key: string
  icon: string
  label: string
  value: string
}

const { t } = useI18n()
const store = useVehicleStore()
const units = useUnits()
const now = useNow()

const status = computed(() => store.currentStatus)
const open = ref(false)

const { session } = useOngoingChargeSession(
  computed(() => store.activeVin),
  computed(() => status.value?.recordedAt ?? null),
)

const energyContext = computed((): ChargeEnergyContext => ({
  vehicleType: store.effectiveVehicleType,
  configuredCapacityKwh: store.hvBatteryCapacityKwh,
}))

const battery = computed(() =>
  status.value
    ? hvBatteryReading(status.value, store.effectiveVehicleType, store.hvBatteryCapacityKwh)
    : null,
)
const soc = computed(() => clampPercent(battery.value?.socPercent ?? null))
const target = computed(() => clampPercent(status.value?.socTargetPercent ?? null))
const powerKw = computed(() => {
  const s = status.value
  return s ? chargerPowerKw(s.obcPowerSinglePhase, s.obcPowerThreePhase, s.hvPower) : null
})
const kind = computed(() => chargeKindNow(status.value?.chargingType ?? null, powerKw.value))

const ready = computed(() =>
  readyAt(status.value?.recordedAt ?? null, status.value?.remainingChargingTime ?? null, now.value),
)

// Each figure the car reports, and only those: the grid below takes its shape from how many there
// are, so a car that reports little gets a short card rather than one with holes.
const stats = computed((): Stat[] => {
  const s = status.value
  if (!s) return []
  const all: (Stat | null)[] = []

  const power = powerKw.value
  all.push(
    power === null
      ? null
      : {
          key: 'power',
          icon: 'bolt-lightning',
          label: t('vehicle.chargingNow.power'),
          value: `${formatNumber(power)} kW`,
        },
  )

  const minutes = s.remainingChargingTime
  all.push(
    minutes === null || minutes <= 0
      ? null
      : {
          key: 'remaining',
          icon: 'clock',
          label: t('vehicle.chargingNow.remaining'),
          value: formatDurationMs(minutes * 60_000, t),
        },
  )

  const gained = session.value ? chargeGained(session.value, energyContext.value) : null
  all.push(
    gained === null
      ? null
      : {
          key: 'added',
          icon: 'battery-half',
          label: t('vehicle.chargingNow.added'),
          value: measureText(gained),
        },
  )

  const range = units.value.measure('distance', s.electricRangeKm, { decimals: 0 })
  all.push(
    range === null
      ? null
      : {
          key: 'range',
          icon: 'road',
          label: t('vehicle.chargingNow.range'),
          value: measureText({
            value: String(approximately(range.value, s.electricRangeEstimated === true)),
            unit: range.unit,
          }),
        },
  )

  return all.filter((stat): stat is Stat => stat !== null)
})

const percentText = computed(() => (soc.value === null ? null : `${formatNumber(soc.value, 0)}%`))
const readyText = computed(() => (ready.value ? formatTime(ready.value) : null))
</script>

<template>
  <div
    class="charging-now"
    role="button"
    tabindex="0"
    :aria-label="t('vehicle.chargingNow.openDetails')"
    @click="open = true"
    @keydown.enter="open = true"
    @keydown.space.prevent="open = true"
  >
    <div class="charging-now__header">
      <font-awesome-icon icon="plug-circle-bolt" class="charging-now__icon" aria-hidden="true" />
      <h2 class="charging-now__title">{{ t('vehicle.chargingNow.title') }}</h2>
      <StatusBadge v-if="kind" variant="info">{{ kind }}</StatusBadge>
      <font-awesome-icon icon="chevron-right" class="status-card__chevron" aria-hidden="true" />
    </div>

    <template v-if="soc !== null">
      <div class="charging-now__level">
        <span class="charging-now__percent">{{ percentText }}</span>
        <span v-if="target !== null" class="charging-now__target">
          {{ t('vehicle.chargingNow.target', { percent: formatNumber(target, 0) }) }}
        </span>
        <span v-if="readyText" class="charging-now__ready">
          {{ t('vehicle.chargingNow.readyAt') }} <strong>{{ readyText }}</strong>
        </span>
      </div>
      <!-- An SVG, so the width of the charge and the mark of the target are attributes: the
           Content Security Policy refuses a style attribute. -->
      <svg
        class="charging-now__bar"
        viewBox="0 0 100 8"
        preserveAspectRatio="none"
        role="progressbar"
        :aria-valuenow="Math.round(soc)"
        aria-valuemin="0"
        aria-valuemax="100"
        :aria-label="t('vehicle.chargingNow.title')"
      >
        <rect class="charging-now__bar-fill" x="0" y="0" :width="soc" height="8" />
        <rect
          v-if="target !== null && target < 100"
          class="charging-now__bar-target"
          :x="Math.min(99, Math.max(0, target - 0.5))"
          y="0"
          width="1"
          height="8"
        />
      </svg>
    </template>

    <div v-if="stats.length > 0" class="charging-now__stats">
      <dl class="charging-now__grid" :class="`charging-now__grid--${stats.length}`">
        <div v-for="stat in stats" :key="stat.key" class="charging-now__stat">
          <dt class="charging-now__stat-label">{{ stat.label }}</dt>
          <dd class="charging-now__stat-value">
            <font-awesome-icon
              :icon="stat.icon"
              class="charging-now__stat-icon"
              aria-hidden="true"
            />
            {{ stat.value }}
          </dd>
        </div>
      </dl>
    </div>

    <DetailModal :open="open" :title="t('vehicle.chargingNow.title')" @close="open = false">
      <ChargingNowDetails
        :vin="store.activeVin"
        :session="session"
        :stored-kwh="battery?.storedKwh ?? null"
        :bms-charge-status="status?.bmsChargeStatus ?? null"
      />
    </DetailModal>
  </div>
</template>
