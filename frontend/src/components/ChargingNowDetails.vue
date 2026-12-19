<script setup lang="ts">
import '@/assets/listDetail.css'
import { computed, toRef } from 'vue'
import { useI18n } from 'vue-i18n'
import type { ChargingNow } from '@/composables/useChargingNow'
import { useChargePower } from '@/composables/useChargePower'
import { useChargePowerChart } from '@/composables/useChargePowerChart'
import { useConnection } from '@/composables/useConnection'
import { useNow } from '@/composables/useNow'
import { useVehicleCommand } from '@/composables/useVehicleCommand'
import type { DetailFigure } from '@/utils/detailFigures'
import { formatNumber, formatTime } from '@/utils/format'
import { gatewayLabel } from '@/utils/gatewayLabel'
import { formatDurationMs } from '@/utils/tripRows'
import CommandButton from './CommandButton.vue'
import CommandFeedback from './CommandFeedback.vue'
import DetailFigureList from './DetailFigureList.vue'
import StatsChartCard from './StatsChartCard.vue'

const props = defineProps<{
  vin: string | null
  /** The charge at the cable; only while it is `charging` is there a charge to stop. */
  charge: ChargingNow
}>()

const i18n = useI18n()
const { t } = i18n
const now = useNow()

const { sending, lastResult, isPending, pendingState, send } = useVehicleCommand()
// Without the server no command reaches the car: the control is hidden meanwhile.
const connection = useConnection()

// Taken as done once the car reports the charge has stopped, not on the gateway's word alone.
function stopCharging() {
  send(props.vin, 'charging', 'false', { isConfirmed: (s) => s.isCharging === false })
}

const session = computed(() => props.charge.session)
const charging = computed(() => props.charge.state === 'charging')
const power = useChargePower(toRef(props, 'vin'), session)
const powerChart = useChargePowerChart(power.points)

// What the overview does not have room for. Each figure the car did not report is left out.
const figures = computed((): DetailFigure[] => {
  const { added, range, storedKwh, bmsChargeStatus } = props.charge
  const current = session.value
  const started = current ? new Date(current.startedAt).getTime() : null
  const ended = current?.endedAt ? new Date(current.endedAt).getTime() : now.value
  const peakKw = current?.maxPowerKw ?? null
  const all: DetailFigure[] = [
    {
      key: 'added',
      icon: 'plug-circle-bolt',
      label: t('vehicle.chargingNow.added'),
      measure: added,
    },
    {
      key: 'duration',
      icon: 'hourglass-half',
      label: t('chargeHistory.duration'),
      measure: started === null ? null : { value: formatDurationMs(ended - started, t), unit: '' },
    },
    {
      key: 'started',
      icon: 'clock',
      label: t('vehicle.chargingNow.started'),
      measure: current ? { value: formatTime(current.startedAt), unit: '' } : null,
    },
    {
      key: 'stored',
      icon: 'battery-half',
      label: t('vehicle.chargingNow.inBattery'),
      measure: storedKwh === null ? null : { value: formatNumber(storedKwh, 1), unit: 'kWh' },
    },
    {
      key: 'peak',
      icon: 'gauge-high',
      label: t('chargeHistory.peakPower'),
      measure: peakKw === null ? null : { value: formatNumber(peakKw, 1), unit: 'kW' },
    },
    {
      key: 'bms',
      icon: 'plug',
      label: t('vehicle.chargingSession.bmsStatus'),
      measure: bmsChargeStatus
        ? {
            value: gatewayLabel(i18n, 'vehicle.chargingSession.bmsStatuses', bmsChargeStatus),
            unit: '',
          }
        : null,
    },
    { key: 'range', icon: 'road', label: t('vehicle.chargingNow.range'), measure: range },
  ]
  return all.filter((figure) => figure.measure !== null)
})
</script>

<template>
  <div class="charging-now-details">
    <DetailFigureList v-if="figures.length > 0" :figures="figures" />

    <StatsChartCard
      v-if="powerChart"
      class="list-detail-item__chart"
      :title="t('chargeHistory.power')"
      icon="chart-line"
      type="line"
      :data="powerChart.data"
      :options="powerChart.options"
      :show-info="false"
    />
    <p v-else-if="power.loading.value" class="text-muted text-sm" aria-live="polite">
      {{ t('common.loading') }}
    </p>
    <div v-else-if="power.error.value" class="text-danger text-sm" role="alert">
      <p>{{ power.error.value }}</p>
      <button type="button" class="btn btn-outline-secondary btn-sm" @click="power.retry()">
        {{ t('common.retry') }}
      </button>
    </div>
    <p v-else class="text-muted text-sm">{{ t('chargeHistory.noPowerData') }}</p>

    <div v-if="charging && connection.reachable" class="detail-list charging-now-details__control">
      <div class="detail-list__item detail-list__item--control">
        <font-awesome-icon icon="bolt" class="detail-list__item-icon" />
        <span class="detail-list__item-label">{{ t('control.charging') }}</span>
        <CommandButton
          class="btn-sm btn-outline-secondary"
          :pending="isPending('charging')"
          :sending="sending === 'charging'"
          :disabled="!vin"
          icon="power-off"
          :label="t('vehicle.chargingNow.stop')"
          :confirm-label="t('control.confirmStopCharging')"
          @click="stopCharging"
        />
      </div>
      <CommandFeedback
        command="charging"
        :pending="pendingState('charging')"
        :last-result="lastResult"
      />
    </div>
  </div>
</template>
