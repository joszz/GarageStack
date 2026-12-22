import { computed, type ComputedRef } from 'vue'
import { useI18n } from 'vue-i18n'
import type { ChargeSession } from '@/services/vehicleApi'
import { useVehicleStore } from '@/stores/vehicle'
import {
  energyGainedKwh,
  type ChargeEnergyContext,
  type ChargingKind,
} from '@/utils/chargeSessions'
import {
  CHARGING_NOW_TITLES,
  chargeKindNow,
  chargingNowState,
  clampPercent,
  readyAt,
  type ChargingNowState,
} from '@/utils/chargingNow'
import { chargerPowerKw, chargingPowerKw, hvBatteryReading } from '@/utils/energy'
import { approximately, formatNumber, formatTime } from '@/utils/format'
import { formatDurationMs } from '@/utils/tripRows'
import type { Measure } from '@/utils/units'
import { chargeGained } from './useChargeSession'
import { useNow } from './useNow'
import { useOngoingChargeSession } from './useOngoingChargeSession'
import { useUnits } from './useUnits'

/** The charge at the cable as the overview shows it, each figure null when there is none to show. */
export interface ChargingNow {
  state: ChargingNowState
  /** The state in words: the details' title and the name of what opens them. */
  title: string
  socPercent: number | null
  targetPercent: number | null
  /**
   * How far the battery is towards the level the charge stops at (the target, or full without
   * one), 0 to 1: 1 once the charge is complete. Null without a level.
   */
  progress: number | null
  /** While charging only. */
  power: Measure | null
  kind: ChargingKind | null
  /** The time left, as text, while charging only. */
  remaining: string | null
  /** The time of day the charge will be done, while charging only. */
  readyAt: string | null
  /** What the charge under way, or the last one, has added. Null while that is still nothing. */
  added: Measure | null
  range: Measure | null
  /** The session under way, or the last one that ended when the car is not charging. */
  session: ChargeSession | null
  storedKwh: number | null
  bmsChargeStatus: string | null
}

// Less than this is a charge that has only just started: nothing to say it added yet.
const NOTHING_ADDED_KWH = 0.05

function addedSoFar(session: ChargeSession, context: ChargeEnergyContext): Measure | null {
  const energy = energyGainedKwh(session, context)
  const { startSocPercent: from, endSocPercent: to } = session
  const points = from !== null && to !== null ? to - from : null
  const added = energy !== null ? energy >= NOTHING_ADDED_KWH : points !== null && points > 0
  return added ? chargeGained(session, context) : null
}

function towardsTarget(
  state: ChargingNowState,
  socPercent: number | null,
  targetPercent: number | null,
): number | null {
  if (state === 'complete') return 1
  if (socPercent === null) return null
  const stopsAt = targetPercent && targetPercent > 0 ? targetPercent : 100
  return Math.min(1, socPercent / stopsAt)
}

/**
 * The charge at the cable of the car on screen, for the overview's gauge, the line under its
 * battery and the details behind them. Null while the cable is out, for a car that does not plug
 * in, and before the car has reported.
 *
 * The charge history is asked for the session only while the cable is in, and at most once a
 * minute of readings: a car reports every few seconds while it charges.
 */
export function useChargingNow(): ComputedRef<ChargingNow | null> {
  const { t } = useI18n()
  const store = useVehicleStore()
  const units = useUnits()
  const now = useNow()

  const status = computed(() => store.currentStatus)
  const battery = computed(() =>
    status.value
      ? hvBatteryReading(status.value, store.effectiveVehicleType, store.hvBatteryCapacityKwh)
      : null,
  )
  const soc = computed(() => clampPercent(battery.value?.socPercent ?? null))
  const state = computed(() =>
    chargingNowState(status.value, soc.value, store.effectiveVehicleType),
  )

  const readingMinute = computed(() => {
    const recorded = status.value ? Date.parse(status.value.recordedAt) : NaN
    return Number.isFinite(recorded) ? Math.floor(recorded / 60_000) : null
  })
  const { session: ongoing, finished } = useOngoingChargeSession(
    computed(() => (state.value === null ? null : store.activeVin)),
    computed(() => `${state.value}|${readingMinute.value}`),
  )

  const energyContext = computed((): ChargeEnergyContext => ({
    vehicleType: store.effectiveVehicleType,
    configuredCapacityKwh: store.hvBatteryCapacityKwh,
  }))

  return computed((): ChargingNow | null => {
    const s = status.value
    const current = state.value
    if (!s || current === null) return null
    const charging = current === 'charging'

    // A reading may leave a field out altogether, which is no figure either. The onboard charger
    // alone tells AC; the power in is the battery's own on DC, which bypasses that charger.
    const single = s.obcPowerSinglePhase ?? null
    const three = s.obcPowerThreePhase ?? null
    const hv = s.hvPower ?? null
    const onboardKw = charging ? (chargerPowerKw(single, three, hv) ?? null) : null
    const powerKw = charging ? chargingPowerKw(single, three, hv) : null
    const minutes = charging ? (s.remainingChargingTime ?? null) : null
    const ready = charging ? readyAt(s.recordedAt, minutes, now.value) : null
    const session = charging ? ongoing.value : finished.value
    const range = units.value.measure('distance', s.electricRangeKm, { decimals: 0 })
    const target = clampPercent(s.socTargetPercent)

    return {
      state: current,
      title: t(CHARGING_NOW_TITLES[current]),
      socPercent: soc.value,
      targetPercent: target,
      progress: towardsTarget(current, soc.value, target),
      power: powerKw === null ? null : { value: formatNumber(powerKw, 1), unit: 'kW' },
      kind: charging ? chargeKindNow(s.chargingType ?? null, onboardKw) : null,
      remaining: minutes === null || minutes <= 0 ? null : formatDurationMs(minutes * 60_000, t),
      readyAt: ready ? formatTime(ready) : null,
      added: session ? addedSoFar(session, energyContext.value) : null,
      range:
        range === null
          ? null
          : {
              value: String(approximately(range.value, s.electricRangeEstimated === true)),
              unit: range.unit,
            },
      session,
      storedKwh: battery.value?.storedKwh ?? null,
      bmsChargeStatus: s.bmsChargeStatus ?? null,
    }
  })
}
