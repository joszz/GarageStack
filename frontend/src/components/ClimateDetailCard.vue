<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { commandReasonText } from '@/utils/commandReason'
import { useRouter } from 'vue-router'
import ExpandableStatusCard from './ExpandableStatusCard.vue'
import DetailListItem from './DetailListItem.vue'
import DetailListSwitch from './DetailListSwitch.vue'
import RangeControl from './RangeControl.vue'
import CommandFeedback from './CommandFeedback.vue'
import ChipGroup from './ChipGroup.vue'
import { useVehicleCommand } from '@/composables/useVehicleCommand'
import { useConnection } from '@/composables/useConnection'
import type { ClimateMode, TelemetrySnapshot } from '@/services/vehicleApi'
import { useUnits } from '@/composables/useUnits'
import { useClimateLabels } from '@/composables/useClimateLabels'
import { useSeatHeating } from '@/composables/useSeatHeating'
import { useClimateSchedulesStore } from '@/stores/climateSchedules'
import { useClimateRunStore } from '@/stores/climateRun'
import { useVehicleStore } from '@/stores/vehicle'
import { useClimateRunLength } from '@/composables/useClimateRunLength'
import { useNow } from '@/composables/useNow'
import { formatNumber, formatTime } from '@/utils/format'
import {
  CLIMATE_RUN_MAX_MINUTES,
  CLIMATE_RUN_STEP_MINUTES,
  CLIMATE_TEMPERATURE_MAX_C,
  CLIMATE_TEMPERATURE_MIN_C,
  climateModeOf,
  type ClimateOnMode,
  type ClimateRunMinutes,
} from '@/utils/climate'

const { t } = useI18n()
const router = useRouter()
const units = useUnits()
const schedules = useClimateSchedulesStore()
const climateRun = useClimateRunStore()
const runLength = useClimateRunLength()
const runOptions = runLength.options
const { temperatureText, temperatureEdges, modeOptions } = useClimateLabels()
const {
  maxLevel: seatMax,
  switchable: seatSwitchable,
  labels: seatLabels,
  text: seatText,
  fit: fitSeat,
} = useSeatHeating()

const props = defineProps<{
  vin: string | null
  climateOn: boolean | null
  climateMode: ClimateMode | null
  remoteTemperature: number | null
  interiorTemperature: number | null
  exteriorTemperature: number | null
  /** The car sent an outside temperature it did not measure: the row stays, without a figure. */
  exteriorUnmeasured?: boolean
  heatedSeatFrontLeft: number | null
  heatedSeatFrontRight: number | null
  rearWindowDefroster: boolean | null
  steeringWheelHeating: boolean | null
}>()

const modalOpen = ref(false)
const applyInProgress = ref(false)
const { sending, lastResult, isPending, pendingState, send, waitUntilSettled } = useVehicleCommand()
// Without the server no command reaches the car: the controls are hidden meanwhile.
const connection = useConnection()
const canSend = computed(() => connection.reachable)

// The status leaves the reading out for a car without it. The vehicle's say counts as well, so
// switching it off in the settings hides the switch at once, before the next status arrives.
const vehicleStore = useVehicleStore()
const offersSteeringWheel = computed(
  () =>
    props.steeringWheelHeating !== null &&
    vehicleStore.activeVehicle?.hasSteeringWheelHeating !== false,
)

// What climate is doing now, and the mode the chips start on: the running one, else normal.
const currentMode = computed(() => climateModeOf(props))
function runningMode(): ClimateOnMode {
  const mode = currentMode.value
  return mode && mode !== 'off' ? mode : 'on'
}

const localClimateOn = ref<boolean | null>(props.climateOn)
const localMode = ref<ClimateOnMode>(runningMode())
const localRearDefroster = ref<boolean | null>(props.rearWindowDefroster)
const localSteeringWheel = ref<boolean | null>(props.steeringWheelHeating)
const sliderTemp = ref<number>(props.remoteTemperature ?? 22)
const seatLeftLocal = ref<number>(fitSeat(props.heatedSeatFrontLeft))
const seatRightLocal = ref<number>(fitSeat(props.heatedSeatFrontRight))

// The car stops remote climate after 10 minutes by itself; a run keeps it on longer, the server
// starting it again each time.
const localRunMinutes = ref<ClimateRunMinutes>(runLength.defaultMinutes.value)

async function prepareRunLength(vin: string) {
  localRunMinutes.value = runLength.defaultMinutes.value
  localRunMinutes.value = await runLength.loadDefault(vin)
}

// The run going on, while its end is still ahead: the server ends it within seconds of that.
const now = useNow(30_000)
const activeRun = computed(() => {
  const run = climateRun.active
  return run && Date.parse(run.until) > now.value ? run : null
})
const runUntil = computed(() => (activeRun.value ? formatTime(activeRun.value.until) : null))
// One step more, which the server caps at the longest run from now: offered while that still adds
// a minute or more. `now` moves on every 30 seconds, so a margin keeps a fresh run from missing it.
const EXTEND_GAIN_MS = 60_000
const canExtend = computed(
  () =>
    activeRun.value !== null &&
    Date.parse(activeRun.value.until) - now.value <=
      CLIMATE_RUN_MAX_MINUTES * 60_000 - EXTEND_GAIN_MS,
)

// A run the car cut short in the last half hour, said once on the card instead of only in a push.
const RUN_FAILURE_SHOWN_MS = 30 * 60_000
const runFailure = computed(() => {
  const run = climateRun.run
  if (!run || run.active || !run.endedAt) return null
  if (run.endReason !== 'restartFailed' && run.endReason !== 'restartUnanswered') return null
  if (now.value - Date.parse(run.endedAt) > RUN_FAILURE_SHOWN_MS) return null
  return run.endReason === 'restartFailed'
    ? t('control.climateRun.restartFailed', {
        detail: run.endDetail ? commandReasonText(run.endDetail, t) : '',
      })
    : t('control.climateRun.restartUnanswered')
})

watch(
  () => props.vin,
  (vin) => {
    if (vin) void climateRun.fetchRun(vin)
  },
  { immediate: true },
)

async function extendRun() {
  if (props.vin) await climateRun.extend(props.vin)
}

watch(modalOpen, (open) => {
  if (open) {
    localClimateOn.value = props.climateOn
    localMode.value = runningMode()
    localRearDefroster.value = props.rearWindowDefroster
    localSteeringWheel.value = props.steeringWheelHeating
    sliderTemp.value = props.remoteTemperature ?? 22
    seatLeftLocal.value = fitSeat(props.heatedSeatFrontLeft)
    seatRightLocal.value = fitSeat(props.heatedSeatFrontRight)
    if (props.vin) {
      schedules.fetchSchedules(props.vin)
      void prepareRunLength(props.vin)
    }
  }
})

function openSchedules() {
  modalOpen.value = false
  router.push({ name: 'climateSchedules' })
}

const summaryValue = computed((): string | null => {
  const parts: string[] = []
  const mode = currentMode.value
  if (mode === 'off') parts.push(t('vehicle.climateOff'))
  else if (mode === 'on') parts.push(t('vehicle.climateOn'))
  else if (mode !== null) parts.push(t(`control.mode.${mode}`))
  if (mode !== 'off' && runUntil.value)
    parts.push(t('control.climateRun.untilShort', { time: runUntil.value }))
  const interior = units.value.format('temperature', props.interiorTemperature)
  if (interior !== null) parts.push(interior)
  return parts.length ? parts.join(' · ') : null
})

const hasAnyData = computed(
  () =>
    props.climateOn !== null ||
    props.remoteTemperature !== null ||
    props.interiorTemperature !== null ||
    props.exteriorTemperature !== null ||
    props.heatedSeatFrontLeft !== null ||
    props.heatedSeatFrontRight !== null ||
    props.rearWindowDefroster !== null ||
    props.steeringWheelHeating !== null,
)

const commandKeys = [
  'climate',
  'rear-defroster',
  'steering-wheel-heating',
  'climate-temperature',
  'seat-left',
  'seat-right',
] as const

const anyPending = computed(() => commandKeys.some((k) => isPending(k)))
// Of the commands Apply sent, one the car has yet to answer says more than one it carried out.
const pendingNow = computed(() => {
  const states = commandKeys.map(pendingState)
  return states.find((s) => s === 'sent') ?? states.find((s) => s !== null) ?? null
})
const isApplying = computed(() => anyPending.value || commandKeys.some((k) => sending.value === k))

const temperatureApplies = computed(() => !localClimateOn.value || localMode.value === 'on')

// Apply switches climate on, or to another mode: that starts a run, of the length chosen here.
const startsClimate = computed(
  () =>
    props.climateOn !== null &&
    localClimateOn.value === true &&
    localMode.value !== currentMode.value,
)

interface ClimateChange {
  command: (typeof commandKeys)[number]
  value: string
  isConfirmed: (s: TelemetrySnapshot) => boolean
}

// What Apply sends, in the order it sends it. The button's enabled state reads the same list, so
// the two cannot disagree about what counts as a change.
const pendingChanges = computed((): ClimateChange[] => {
  const changes: ClimateChange[] = []
  const targetMode: ClimateMode = localClimateOn.value ? localMode.value : 'off'
  const temperature = sliderTemp.value
  // Fan only and front defrost take no temperature; the gateway would restart normal climate
  // to apply one while either is running.
  if (
    temperatureApplies.value &&
    (props.climateOn !== null || props.remoteTemperature !== null) &&
    temperature !== (props.remoteTemperature ?? 22)
  )
    changes.push({
      command: 'climate-temperature',
      value: String(temperature),
      isConfirmed: (s) => s.remoteTemperature === temperature,
    })
  if (props.climateOn !== null && targetMode !== currentMode.value)
    changes.push({
      command: 'climate',
      value: targetMode,
      isConfirmed: (s) => climateModeOf(s) === targetMode,
    })
  const defroster = localRearDefroster.value
  if (props.rearWindowDefroster !== null && defroster !== props.rearWindowDefroster)
    changes.push({
      command: 'rear-defroster',
      value: defroster ? 'on' : 'off',
      isConfirmed: (s) => s.rearWindowDefroster === defroster,
    })
  // The gateway reports every car's steering wheel, heated or not, so the switch is offered
  // whenever a value came in, as the gateway's own Home Assistant switch is.
  const steeringWheel = localSteeringWheel.value
  if (props.steeringWheelHeating !== null && steeringWheel !== props.steeringWheelHeating)
    changes.push({
      command: 'steering-wheel-heating',
      value: String(steeringWheel),
      isConfirmed: (s) => s.steeringWheelHeating === steeringWheel,
    })
  // Only where the car's seat heating can be switched remotely, and against the reported level as
  // the control shows it: an on/off seat reported at a higher level reads as on, not as a change.
  const seatLeft = seatLeftLocal.value
  if (
    seatSwitchable.value &&
    props.heatedSeatFrontLeft !== null &&
    seatLeft !== fitSeat(props.heatedSeatFrontLeft)
  )
    changes.push({
      command: 'seat-left',
      value: String(seatLeft),
      isConfirmed: (s) => fitSeat(s.heatedSeatFrontLeft) === seatLeft,
    })
  const seatRight = seatRightLocal.value
  if (
    seatSwitchable.value &&
    props.heatedSeatFrontRight !== null &&
    seatRight !== fitSeat(props.heatedSeatFrontRight)
  )
    changes.push({
      command: 'seat-right',
      value: String(seatRight),
      isConfirmed: (s) => fitSeat(s.heatedSeatFrontRight) === seatRight,
    })
  return changes
})

const hasPendingChanges = computed(() => pendingChanges.value.length > 0)

// The real vehicle API only processes one command at a time (each can take up to ~30s
// to reach the car), so a batch of changes must be sent one at a time, waiting for each
// to settle before sending the next - firing them all at once queues later commands
// behind earlier ones and makes them miss their own confirmation window. The first command
// that fails ends the batch: a car that refused one (asleep, out of reach) refuses the rest
// too, and the next send would clear the error before anyone read it.
async function applyAll() {
  applyInProgress.value = true
  try {
    const changes = pendingChanges.value
    for (const [index, change] of changes.entries()) {
      const sent = await send(props.vin, change.command, change.value, {
        isConfirmed: change.isConfirmed,
        moreToCome: index < changes.length - 1,
      })
      if (!sent) break
      await waitUntilSettled(change.command)
      if (lastResult.value?.ok === false) break
      // Right after the car took it, so the run counts its cycles from when climate came on.
      if (change.command === 'climate' && change.value !== 'off' && props.vin)
        await climateRun.start(props.vin, change.value as ClimateOnMode, localRunMinutes.value)
    }
  } finally {
    applyInProgress.value = false
  }
}

const controlsDisabled = computed(() => isApplying.value || !props.vin)
</script>

<template>
  <ExpandableStatusCard
    v-if="hasAnyData"
    icon="wind"
    :title="t('control.climate')"
    :value="summaryValue"
    :variant="climateOn ? 'info' : undefined"
    v-model:open="modalOpen"
  >
    <div class="detail-list">
      <RangeControl
        v-if="canSend && (climateOn !== null || remoteTemperature !== null)"
        v-model="sliderTemp"
        icon="temperature-half"
        :label="t('control.temperature')"
        :value-text="temperatureText(sliderTemp)"
        :min="CLIMATE_TEMPERATURE_MIN_C"
        :max="CLIMATE_TEMPERATURE_MAX_C"
        :edge-labels="temperatureEdges"
        :disabled="controlsDisabled || !temperatureApplies"
      />

      <DetailListSwitch
        v-if="canSend && climateOn !== null"
        v-model="localClimateOn"
        icon="wind"
        :label="t('control.climate')"
        :disabled="controlsDisabled"
      />

      <div v-if="canSend && climateOn !== null && localClimateOn" class="detail-list__item">
        <font-awesome-icon icon="sliders" class="detail-list__item-icon" />
        <ChipGroup
          v-model="localMode"
          :options="modeOptions"
          :group-label="t('control.mode.label')"
          :disabled="controlsDisabled"
        />
      </div>

      <div v-if="canSend && startsClimate" class="detail-list__item">
        <font-awesome-icon icon="clock" class="detail-list__item-icon" />
        <ChipGroup
          v-model="localRunMinutes"
          :options="runOptions"
          :group-label="t('control.climateRun.length')"
          :disabled="controlsDisabled"
        />
      </div>

      <div
        v-if="activeRun && climateOn && !startsClimate"
        class="detail-list__item detail-list__item--control"
      >
        <font-awesome-icon icon="clock" class="detail-list__item-icon" />
        <span class="detail-list__item-label">{{
          t('control.climateRun.until', { time: runUntil })
        }}</span>
        <button
          v-if="canSend && canExtend"
          type="button"
          class="btn btn-sm btn-outline-secondary"
          :disabled="climateRun.loading"
          @click="extendRun"
        >
          <font-awesome-icon icon="plus" />
          {{
            t('control.climateRun.extend', { minutes: formatNumber(CLIMATE_RUN_STEP_MINUTES, 0) })
          }}
        </button>
      </div>
      <p v-if="runFailure" class="detail-list__feedback text-danger" role="status">
        {{ runFailure }}
      </p>

      <DetailListSwitch
        v-if="canSend && rearWindowDefroster !== null"
        v-model="localRearDefroster"
        icon="car-rear"
        :label="t('control.rearDefroster')"
        :disabled="controlsDisabled"
      />

      <DetailListSwitch
        v-if="canSend && offersSteeringWheel"
        v-model="localSteeringWheel"
        icon="fire"
        :label="t('control.steeringWheelHeating')"
        :disabled="controlsDisabled"
      />

      <!-- Interior temperature (read-only) -->
      <DetailListItem
        v-if="interiorTemperature !== null"
        icon="thermometer-half"
        :value="units.format('temperature', interiorTemperature)"
        :label="t('vehicle.temperature.interior')"
      />

      <!-- Exterior temperature (read-only) -->
      <DetailListItem
        v-if="exteriorTemperature !== null || exteriorUnmeasured"
        icon="temperature-low"
        :value="
          units.format('temperature', exteriorTemperature) ?? t('vehicle.temperature.noReading')
        "
        :label="t('vehicle.temperature.exterior')"
      />

      <RangeControl
        v-if="canSend && seatSwitchable && heatedSeatFrontLeft !== null"
        v-model="seatLeftLocal"
        icon="couch"
        :label="t('vehicle.climateDetail.seatLeft')"
        :value-text="seatText(seatLeftLocal)"
        :min="0"
        :max="seatMax"
        :tick-labels="seatLabels"
        :disabled="controlsDisabled"
      />

      <RangeControl
        v-if="canSend && seatSwitchable && heatedSeatFrontRight !== null"
        v-model="seatRightLocal"
        icon="couch"
        :label="t('vehicle.climateDetail.seatRight')"
        :value-text="seatText(seatRightLocal)"
        :min="0"
        :max="seatMax"
        :tick-labels="seatLabels"
        :disabled="controlsDisabled"
      />

      <!-- MG offers no remote seat heating on this car: what the car reports, read-only. -->
      <template v-if="!seatSwitchable">
        <DetailListItem
          v-if="heatedSeatFrontLeft !== null"
          icon="couch"
          :value="seatText(heatedSeatFrontLeft)"
          :label="t('vehicle.climateDetail.seatLeft')"
        />
        <DetailListItem
          v-if="heatedSeatFrontRight !== null"
          icon="couch"
          :value="seatText(heatedSeatFrontRight)"
          :label="t('vehicle.climateDetail.seatRight')"
        />
        <p
          v-if="heatedSeatFrontLeft !== null || heatedSeatFrontRight !== null"
          class="detail-list__feedback text-muted"
        >
          {{ t('vehicle.climateDetail.seatNotRemote') }}
        </p>
      </template>
    </div>

    <div class="detail-list mt-3">
      <button
        type="button"
        class="detail-list__item detail-list__item--link"
        @click="openSchedules"
      >
        <font-awesome-icon icon="calendar-days" class="detail-list__item-icon" />
        <span class="detail-list__item-label">{{ t('climateSchedules.title') }}</span>
        <span class="text-muted">{{
          t('climateSchedules.activeCount', schedules.activeSchedules.length)
        }}</span>
        <font-awesome-icon icon="chevron-right" class="status-card__chevron" aria-hidden="true" />
      </button>
    </div>

    <template #footer="{ close }">
      <CommandFeedback
        class="detail-modal__footer-status"
        :command="lastResult?.key ?? ''"
        :pending="pendingNow"
        :last-result="lastResult"
      />
      <button class="btn btn-outline-secondary" @click="close">
        {{ t('common.cancel') }}
      </button>
      <button
        v-if="canSend"
        class="btn btn-primary"
        :class="anyPending ? 'btn--pending' : ''"
        :disabled="applyInProgress || !vin || !hasPendingChanges"
        @click="applyAll"
      >
        <font-awesome-icon v-if="isApplying" icon="spinner" spin />
        {{ t('common.apply') }}
      </button>
    </template>
  </ExpandableStatusCard>
</template>
