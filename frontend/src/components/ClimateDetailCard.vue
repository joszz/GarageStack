<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRouter } from 'vue-router'
import ExpandableStatusCard from './ExpandableStatusCard.vue'
import DetailListItem from './DetailListItem.vue'
import DetailListSwitch from './DetailListSwitch.vue'
import RangeControl from './RangeControl.vue'
import CommandFailure from './CommandFailure.vue'
import ChipGroup from './ChipGroup.vue'
import { useVehicleCommand } from '@/composables/useVehicleCommand'
import { useConnection } from '@/composables/useConnection'
import type { ClimateMode, TelemetrySnapshot } from '@/services/vehicleApi'
import { useUnits } from '@/composables/useUnits'
import { useClimateLabels } from '@/composables/useClimateLabels'
import { useClimateSchedulesStore } from '@/stores/climateSchedules'
import { useClimateRunStore } from '@/stores/climateRun'
import { useVehicleStore } from '@/stores/vehicle'
import { useNow } from '@/composables/useNow'
import { formatNumber, formatTime } from '@/utils/format'
import {
  CLIMATE_RUN_MAX_MINUTES,
  CLIMATE_RUN_STEP_MINUTES,
  CLIMATE_TEMPERATURE_MAX_C,
  CLIMATE_TEMPERATURE_MIN_C,
  SEAT_LEVEL_MAX,
  climateModeOf,
  climateRunMinutesOf,
  climateRunOptions,
  type ClimateOnMode,
  type ClimateRunMinutes,
} from '@/utils/climate'

const { t } = useI18n()
const router = useRouter()
const units = useUnits()
const schedules = useClimateSchedulesStore()
const climateRun = useClimateRunStore()
const vehicleStore = useVehicleStore()
const { temperatureText, temperatureEdges, seatLabels, seatText, modeOptions } = useClimateLabels()

const props = defineProps<{
  vin: string | null
  climateOn: boolean | null
  climateMode: ClimateMode | null
  remoteTemperature: number | null
  interiorTemperature: number | null
  exteriorTemperature: number | null
  heatedSeatFrontLeft: number | null
  heatedSeatFrontRight: number | null
  rearWindowDefroster: boolean | null
  steeringWheelHeating: boolean | null
}>()

const modalOpen = ref(false)
const applyInProgress = ref(false)
const { sending, lastResult, isPending, send, waitUntilSettled } = useVehicleCommand()
// Without the server no command reaches the car: the controls are hidden meanwhile.
const connection = useConnection()
const canSend = computed(() => connection.reachable)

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
const seatLeftLocal = ref<number>(props.heatedSeatFrontLeft ?? 0)
const seatRightLocal = ref<number>(props.heatedSeatFrontRight ?? 0)

// The car stops remote climate after 10 minutes by itself; a run keeps it on longer, the server
// starting it again each time. Its length starts on the car's own setting, else the server's.
const defaultRunMinutes = computed(() => {
  const settings = vehicleStore.vehicleSettings
  return climateRunMinutesOf(
    settings?.values.climateRunMinutes ?? settings?.defaults.climateRunMinutes,
  )
})
const localRunMinutes = ref<ClimateRunMinutes>(defaultRunMinutes.value)
const runOptions = computed(() =>
  climateRunOptions((minutes) =>
    t('control.climateRun.minutes', { minutes: formatNumber(minutes, 0) }),
  ),
)

async function prepareRunLength(vin: string) {
  localRunMinutes.value = defaultRunMinutes.value
  if (vehicleStore.vehicleSettings) return
  try {
    await vehicleStore.fetchSettings(vin)
    localRunMinutes.value = defaultRunMinutes.value
  } catch {
    // Without the car's settings the run starts on the car's own 10 minutes.
  }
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
    ? t('control.climateRun.restartFailed', { detail: run.endDetail ?? '' })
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
    seatLeftLocal.value = props.heatedSeatFrontLeft ?? 0
    seatRightLocal.value = props.heatedSeatFrontRight ?? 0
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
  const seatLeft = seatLeftLocal.value
  if (props.heatedSeatFrontLeft !== null && seatLeft !== props.heatedSeatFrontLeft)
    changes.push({
      command: 'seat-left',
      value: String(seatLeft),
      isConfirmed: (s) => s.heatedSeatFrontLeft === seatLeft,
    })
  const seatRight = seatRightLocal.value
  if (props.heatedSeatFrontRight !== null && seatRight !== props.heatedSeatFrontRight)
    changes.push({
      command: 'seat-right',
      value: String(seatRight),
      isConfirmed: (s) => s.heatedSeatFrontRight === seatRight,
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
    for (const change of pendingChanges.value) {
      const sent = await send(props.vin, change.command, change.value, {
        isConfirmed: change.isConfirmed,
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
        v-if="canSend && steeringWheelHeating !== null"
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
        v-if="exteriorTemperature !== null"
        icon="temperature-low"
        :value="units.format('temperature', exteriorTemperature)"
        :label="t('vehicle.temperature.exterior')"
      />

      <RangeControl
        v-if="canSend && heatedSeatFrontLeft !== null"
        v-model="seatLeftLocal"
        icon="couch"
        :label="t('vehicle.climateDetail.seatLeft')"
        :value-text="seatText(seatLeftLocal)"
        :min="0"
        :max="SEAT_LEVEL_MAX"
        :tick-labels="seatLabels"
        :disabled="controlsDisabled"
      />

      <RangeControl
        v-if="canSend && heatedSeatFrontRight !== null"
        v-model="seatRightLocal"
        icon="couch"
        :label="t('vehicle.climateDetail.seatRight')"
        :value-text="seatText(seatRightLocal)"
        :min="0"
        :max="SEAT_LEVEL_MAX"
        :tick-labels="seatLabels"
        :disabled="controlsDisabled"
      />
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
      <CommandFailure
        v-if="lastResult && !lastResult.ok && !anyPending"
        class="me-auto"
        :detail="lastResult.detail"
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
        {{ anyPending ? t('control.pending') : t('common.apply') }}
      </button>
    </template>
  </ExpandableStatusCard>
</template>
