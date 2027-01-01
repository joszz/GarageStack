import { ref, watch, getCurrentInstance, onUnmounted } from 'vue'
import { vehicleApi, type CommandResult, type TelemetrySnapshot } from '@/services/vehicleApi'
import { useVehicleStore } from '@/stores/vehicle'
import { haptic } from '@/utils/haptics'

// The gateway answers once the SAIC API has confirmed the command, which it polls for up to 30s,
// so an answer can land a few seconds past that. Matches the API's VehicleCommandGate hold.
const PENDING_TIMEOUT_MS = 45_000

export interface SendOptions {
  /** Whether live telemetry shows the command took effect. */
  isConfirmed?: (snapshot: TelemetrySnapshot) => boolean
  /**
   * Called once the command is confirmed: by telemetry when `isConfirmed` is given, otherwise by
   * the gateway reporting that the car carried it out.
   */
  onConfirmed?: () => void
  /** Called when the gateway reports that the car refused the command. */
  onRejected?: () => void
  /**
   * Called when the gateway reports that the car carried out a command with an `isConfirmed`
   * check, before telemetry shows it: the moment a card can show the new state.
   */
  onAccepted?: () => void
  /**
   * Whether more commands of the same press follow. The phone then vibrates for the last one's
   * success only; a failure is felt whichever command it was.
   */
  moreToCome?: boolean
}

export interface CommandOutcome {
  key: string
  ok: boolean
  /** The gateway's reason when the car refused the command, otherwise null. */
  detail: string | null
  /**
   * Sent, but neither the gateway nor telemetry answered before the wait ran out: the car may
   * still carry it out, or never have heard of it.
   */
  noAnswer?: boolean
}

// 'sent': the gateway has not answered, so it may still be busy with the command. 'accepted': the
// car carried it out and the gateway is free again; only telemetry showing it is still awaited.
export type PendingState = 'sent' | 'accepted'

export function useVehicleCommand() {
  const store = useVehicleStore()
  const sending = ref<string | null>(null)
  const lastResult = ref<CommandOutcome | null>(null)
  const pendingSet = ref<Record<string, PendingState>>({})
  const timers = new Map<string, ReturnType<typeof setTimeout>>()
  const watchers = new Map<string, () => void>()
  const sendOptions = new Map<string, SendOptions>()
  // Commands of this instance the gateway has not answered yet, each listed once in the store's
  // awaitingAnswer, so the favicon and the other screens' buttons see them too.
  const awaitingAnswer = new Set<string>()

  function setAwaitingAnswer(key: string, awaiting: boolean) {
    if (awaiting && !awaitingAnswer.has(key)) {
      awaitingAnswer.add(key)
      store.markAwaitingAnswer(key)
    } else if (!awaiting && awaitingAnswer.delete(key)) {
      store.clearAwaitingAnswer(key)
    }
  }

  function isPending(key: string): boolean {
    return key in pendingSet.value
  }

  /** How far a pending command got, for the line under its controls; null when it is not pending. */
  function pendingState(key: string): PendingState | null {
    return pendingSet.value[key] ?? null
  }

  function setPending(key: string, state: PendingState) {
    pendingSet.value = { ...pendingSet.value, [key]: state }
    setAwaitingAnswer(key, state === 'sent')
  }

  // The real vehicle API processes one command at a time and can take up to ~30s per
  // command, so callers that need to send several commands in one batch must wait for
  // each to settle (answered, confirmed or timed out) before sending the next - otherwise
  // they queue up behind each other on the gateway and miss their own confirmation window.
  function waitUntilSettled(key: string): Promise<void> {
    if (pendingSet.value[key] !== 'sent') return Promise.resolve()
    return new Promise((resolve) => {
      const stop = watch(
        () => pendingSet.value[key],
        (state) => {
          if (state !== 'sent') {
            stop()
            resolve()
          }
        },
      )
    })
  }

  function clearPending(key: string) {
    const t = timers.get(key)
    if (t) {
      clearTimeout(t)
      timers.delete(key)
    }
    const stopWatcher = watchers.get(key)
    if (stopWatcher) {
      stopWatcher()
      watchers.delete(key)
    }
    sendOptions.delete(key)
    setAwaitingAnswer(key, false)
    if (key in pendingSet.value) {
      const { [key]: _, ...rest } = pendingSet.value
      pendingSet.value = rest
    }
  }

  // An answer can take half a minute, by which time the eyes are often off the screen: the phone
  // vibrates for it as well. Not once the card is gone, which hears no answer and would call a
  // command still on its way failed.
  let gone = false

  function feelDone(options: SendOptions | undefined) {
    if (!gone && !options?.moreToCome) haptic('done')
  }

  function feelFailed() {
    if (!gone) haptic('failed')
  }

  // An answer names a command, not a request, so only one this instance sent and is still waiting
  // on is taken as its own: the same command from another tab, or one already given up on, passes by.
  function applyGatewayAnswer(result: CommandResult) {
    const key = result.command
    if (pendingSet.value[key] !== 'sent') return
    const options = sendOptions.get(key)
    const { isConfirmed, onConfirmed, onRejected, onAccepted } = options ?? {}

    if (!result.success) {
      clearPending(key)
      lastResult.value = { key, ok: false, detail: result.detail }
      feelFailed()
      onRejected?.()
      return
    }
    feelDone(options)
    if (isConfirmed) {
      setPending(key, 'accepted')
      onAccepted?.()
    } else {
      clearPending(key)
      onConfirmed?.()
    }
  }

  // The wait ran out. A command the car carried out is done, whatever telemetry still shows; one
  // nobody answered is said so, unless a later command has its own result showing by now.
  function giveUp(key: string) {
    const unanswered = pendingSet.value[key] === 'sent'
    clearPending(key)
    if (unanswered && lastResult.value?.key === key) {
      lastResult.value = { key, ok: true, detail: null, noAnswer: true }
      feelFailed()
    }
  }

  // Synchronous, so two answers arriving in one tick (SignalR can deliver several messages in one
  // frame) are both seen rather than only the last.
  watch(
    () => store.lastCommandResult,
    (result) => {
      if (result) applyGatewayAnswer(result)
    },
    { flush: 'sync' },
  )

  if (getCurrentInstance()) {
    onUnmounted(() => {
      gone = true
      timers.forEach((t) => clearTimeout(t))
      timers.clear()
      watchers.forEach((stop) => stop())
      watchers.clear()
      // Nothing here hears the answer any more, so the favicon no longer waits on it either.
      awaitingAnswer.forEach((key) => setAwaitingAnswer(key, false))
    })
  }

  async function send(
    vin: string | null | undefined,
    command: string,
    value: string,
    options: SendOptions = {},
  ): Promise<boolean> {
    if (!vin || isPending(command)) return false
    sending.value = command
    lastResult.value = null
    store.markSending(command)
    try {
      await vehicleApi.sendCommand(vin, command, value)
      lastResult.value = { key: command, ok: true, detail: null }
      setPending(command, 'sent')
      sendOptions.set(command, options)
      timers.set(
        command,
        setTimeout(() => giveUp(command), PENDING_TIMEOUT_MS),
      )
      const { isConfirmed, onConfirmed } = options
      if (isConfirmed) {
        const stopWatch = watch(
          () => store.currentStatus,
          (snapshot) => {
            if (snapshot && isConfirmed(snapshot)) {
              // Telemetry can be ahead of the gateway's answer, which was felt otherwise.
              if (pendingState(command) === 'sent') feelDone(options)
              clearPending(command)
              onConfirmed?.()
            }
          },
        )
        watchers.set(command, stopWatch)
      }
      return true
    } catch {
      lastResult.value = { key: command, ok: false, detail: null }
      feelFailed()
      return false
    } finally {
      sending.value = null
      store.clearSending(command)
    }
  }

  return { sending, lastResult, isPending, pendingState, send, waitUntilSettled }
}
