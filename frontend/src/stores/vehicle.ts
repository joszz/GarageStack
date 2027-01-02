import { defineStore } from 'pinia'
import { ref, shallowRef, computed, nextTick, watch, type ShallowRef } from 'vue'
import {
  vehicleApi,
  type Vehicle,
  type VehicleType,
  type SettableVehicleType,
  type VehicleSettings,
  type VehicleSettingsValues,
  type TelemetrySnapshot,
  type DailyStat,
  type Trip,
  type TripPoint,
  type TripSummary,
  type CommandResult,
} from '@/services/vehicleApi'
import { EQUIPMENT, type Equipment } from '@/utils/equipment'
import { browserTimeZone, localDateKey } from '@/utils/dates'
import { counterScale, type CounterScale } from '@/utils/energy'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { useAuthStore } from '@/stores/auth'
import { useLoadingTracker } from '@/composables/useLoadingTracker'
import { readLastVin, rememberVin } from '@/utils/lastVin'
import { readLastKnownState, saveLastKnownState } from '@/utils/lastKnownState'
import { newestRequest } from '@/utils/newestRequest'
import { vehicleLabels } from '@/utils/vehicleLabels'
import { followTrail } from '@/utils/liveTrail'

// Defined with the API contract it comes from; re-exported here because every view reads the
// vehicle's type through this store.
export type { VehicleType }

/**
 * Stores an answer unless it equals the one already held. A refetch that finds nothing new (back
 * on the tab after a moment, a push about a reading already shown) then keeps the old object, so
 * nothing that reads it computes or renders again: on the dashboard that is every card.
 */
function keepIfUnchanged<T>(target: ShallowRef<T>, answer: T): void {
  if (JSON.stringify(target.value) !== JSON.stringify(answer)) target.value = answer
}

export const useVehicleStore = defineStore('vehicle', () => {
  const uiSettings = useUiSettingsStore()

  // The car as this browser last loaded it, shown until the server answers, and instead of
  // nothing when it cannot be reached. Only for a session still held: the copy is forgotten on
  // sign-out, and a stale one must not show before the login page.
  const saved = useAuthStore().isAuthenticated ? readLastKnownState() : null
  // True while the car on screen is that saved copy rather than what the server said this visit.
  const showingSavedState = ref(saved !== null)
  // The saved list is only a stand-in: the first fetchVehicles still asks the server.
  let vehiclesFromSave = saved !== null

  const vehicles = ref<Vehicle[]>(saved?.vehicles ?? [])
  // Whether the server has answered with the list this visit, so an empty list means no car
  // rather than one still on its way.
  const vehiclesListed = ref(false)
  const vehicleConfig = ref<Record<string, string>>(saved?.config ?? {})
  // shallowRef: these are only ever replaced wholesale on fetch, never mutated
  // field-by-field, so deep reactivity on every GPS point/telemetry snapshot is wasted work.
  const currentStatus = shallowRef<TelemetrySnapshot | null>(saved?.status ?? null)
  const dailyStats = shallowRef<DailyStat[]>([])
  // Today's row of those statistics for the dashboard, kept apart from the statistics page's
  // period. The API checks today's energy counter against every reading of the day, which the
  // live status alone cannot (utils/energy).
  const todayStat = shallowRef<DailyStat | null>(null)
  const todayStatRequests = newestRequest()
  let todayStatVin: string | null = null
  const trips = shallowRef<Trip[]>([])
  // Separate from `trips`, which the map fills with a period of trips and all their fixes: the
  // dashboard needs only the newest trip, and the statistics page only the figures of a period.
  const latestTrip = shallowRef<Trip | null>(saved?.latestTrip ?? null)
  // Where the car has been on the trip it is driving, from its live readings: the newest trip as
  // fetched ends where it was then, and the maps draw on from there (utils/liveTrail).
  const liveTrail = shallowRef<readonly TripPoint[]>([])
  const tripSummaries = shallowRef<TripSummary[]>([])
  const { loading, withLoading } = useLoadingTracker()
  // Commands whose request is on its way to the API, once per request.
  const sendingCommands = ref<string[]>([])
  // Commands the API took that the gateway has not answered yet, once per useVehicleCommand
  // waiting on one: the request returns at once, the car takes up to ~30s.
  const awaitingAnswer = ref<string[]>([])
  // Any command still busy, which turns the favicon orange.
  const anySending = computed(
    () => sendingCommands.value.length > 0 || awaitingAnswer.value.length > 0,
  )
  // Fresh data on its way: a fetch, or a refresh asked of the car from any screen, from the press
  // until the gateway answers. Turns the Refresh icon and runs the line under a phone's top bar.
  const refreshing = computed(
    () =>
      loading.value ||
      sendingCommands.value.includes('refresh') ||
      awaitingAnswer.value.includes('refresh'),
  )

  function withoutOne(commands: string[], command: string): string[] {
    const index = commands.indexOf(command)
    return index < 0 ? commands : commands.filter((_, i) => i !== index)
  }

  function markSending(command: string) {
    sendingCommands.value = [...sendingCommands.value, command]
  }

  function clearSending(command: string) {
    sendingCommands.value = withoutOne(sendingCommands.value, command)
  }

  function markAwaitingAnswer(command: string) {
    awaitingAnswer.value = [...awaitingAnswer.value, command]
  }

  function clearAwaitingAnswer(command: string) {
    awaitingAnswer.value = withoutOne(awaitingAnswer.value, command)
  }

  // Each fetch action gets its own error ref so concurrent calls (e.g. Promise.all on
  // mount) can't have one action's success silently overwrite another action's error.
  const vehiclesError = ref<Error | null>(null)
  const statusError = ref<Error | null>(null)
  const dailyStatsError = ref<Error | null>(null)
  const tripsError = ref<Error | null>(null)
  const latestTripError = ref<Error | null>(null)
  const tripSummariesError = ref<Error | null>(null)
  const lastUpdated = ref<Date | null>(null)

  // Reactive one-shot flags set for a single tick when specific state transitions occur.
  const tripJustCompleted = ref(false)
  const chargingJustCompleted = ref(false)

  // The gateway's latest answer to a command. Each answer is a new object, so a watcher sees it
  // even when it repeats the previous one; useVehicleCommand picks out the ones it is waiting on.
  const lastCommandResult = shallowRef<CommandResult | null>(null)

  // The vehicle list rarely changes during a session, so every view (Dashboard, Map, Statistics)
  // calling fetchVehicles() on mount would otherwise re-fetch it on every navigation. Skip the
  // request once it's already populated unless the caller explicitly asks for a fresh copy. The
  // sections of a page that ask as they open share the request under way.
  let listing: Promise<void> | null = null
  function fetchVehicles(force = false): Promise<void> {
    if (!force) {
      if (!vehiclesFromSave && vehicles.value.length > 0) return Promise.resolve()
      if (listing) return listing
    }
    const request = listVehicles().finally(() => {
      if (listing === request) listing = null
    })
    listing = request
    return request
  }

  async function listVehicles() {
    await withLoading(vehiclesError, async () => {
      vehicles.value = await vehicleApi.list()
      vehiclesFromSave = false
      vehiclesListed.value = true
      if (activeVin.value) rememberVin(activeVin.value)
      saveState()
    })
    void moveBrowserTypeToCar()
  }

  // A type chosen in this account's browser settings before the type moved to the car is saved
  // to the car once, so the server (the Worker's alerts, the charge history, which settings it
  // takes) treats the car as the browser already does. Only with one car, whose own type is not
  // set: the older choice belongs to no car in particular. Views mount once the account's
  // settings are in (router), so the browser's value here is the account's. A failed save keeps
  // it, to be tried again with the next list.
  let movingType = false
  async function moveBrowserTypeToCar() {
    const legacy = uiSettings.vehicleTypeOverride
    const car = vehicles.value.length === 1 ? vehicles.value[0] : null
    if (vehiclesFromSave || movingType || !car || car.vehicleTypeOverride) return
    if (legacy === 'auto' || legacy === 'unknown') return
    movingType = true
    try {
      // A plain hybrid keeps no battery size of its own, as when the type is picked by hand.
      await saveSettings(
        car.vin,
        legacy === 'hev'
          ? { vehicleType: legacy, hvBatteryCapacityKwh: null }
          : { vehicleType: legacy },
      )
      uiSettings.vehicleTypeOverride = 'auto'
    } catch {
      // Offline, or refused: the browser's choice keeps applying meanwhile.
    } finally {
      movingType = false
    }
  }

  // Every answer the dashboard shows is written through to the saved copy, so it is as fresh as
  // the last thing the server said. Nothing is saved before the car is known.
  function saveState() {
    if (!activeVin.value) return
    saveLastKnownState({
      vehicles: vehicles.value,
      status: currentStatus.value,
      config: vehicleConfig.value,
      latestTrip: latestTrip.value,
    })
  }

  function takeStatus(snapshot: TelemetrySnapshot) {
    keepIfUnchanged(currentStatus, snapshot)
    liveTrail.value = followTrail(liveTrail.value, snapshot)
    showingSavedState.value = false
    lastUpdated.value = new Date()
    saveState()
  }

  // Kept on the vehicle by the API, so the list copy is updated in place rather than re-fetched.
  async function setEquipment(vin: string, equipment: Equipment, enabled: boolean) {
    const saved = await vehicleApi.setEquipment(vin, equipment, enabled)
    const field = EQUIPMENT[equipment].field
    vehicles.value = vehicles.value.map((v) =>
      v.vin === vin ? { ...v, [field]: saved.enabled } : v,
    )
    // The status leaves out what a car without the equipment reports, so it may read otherwise now.
    if (vin === activeVin.value) await fetchStatus(vin)
  }

  // True for an answer about a car other than the one shown: one switched away from while the
  // answer was on its way. Before the list is in, no car is known and the dashboard's early guess
  // (see DashboardView) is let through.
  function isForAnotherCar(vin: string): boolean {
    return activeVin.value !== null && vin !== activeVin.value
  }

  // The check withLoading takes for a request about `vin`: its failure is kept only while that
  // car is still the one shown, as its answer is.
  function whileCarShown(vin: string): () => boolean {
    return () => !isForAnotherCar(vin)
  }

  // The same for an answer about a period, which is also replaced by a newer request for it: picking
  // another period while the first is still loading leaves two answers on their way, and the longer
  // period's, the slower one, would otherwise land last and show under the other's name.
  const periodRequests = {
    dailyStats: newestRequest(),
    trips: newestRequest(),
    tripSummaries: newestRequest(),
  }
  function whileNewest(what: keyof typeof periodRequests, vin: string): () => boolean {
    const isNewest = periodRequests[what].start()
    return () => isNewest() && !isForAnotherCar(vin)
  }

  // The car's own settings with the deployment's defaults, for the settings page. Only the
  // active car's: whichever car is edited is the one the page names. Dropped on a switch, and an
  // answer for a car switched away from is not kept.
  const vehicleSettings = shallowRef<VehicleSettings | null>(null)

  async function fetchSettings(vin: string) {
    const answer = await vehicleApi.settings(vin)
    if (!isForAnotherCar(vin)) vehicleSettings.value = answer
  }

  // The list is fetched again after a save: the battery size it carries is the one in effect,
  // which the server works out from the car's type and the deployment's default.
  async function saveSettings(vin: string, changes: Partial<VehicleSettingsValues>) {
    const answer = await vehicleApi.updateSettings(vin, changes)
    if (!isForAnotherCar(vin)) vehicleSettings.value = answer
    await fetchVehicles(true)
  }

  async function fetchStatus(vin: string) {
    await withLoading(
      statusError,
      async () => {
        const snapshot = await vehicleApi.status(vin)
        if (isForAnotherCar(vin)) return
        takeStatus(snapshot)
      },
      whileCarShown(vin),
    )
  }

  async function fetchConfig(vin: string) {
    try {
      const config = await vehicleApi.config(vin)
      if (isForAnotherCar(vin)) return
      vehicleConfig.value = config
      saveState()
    } catch {
      // config may not exist yet
    }
  }

  async function fetchDailyStats(vin: string, from: string, to: string) {
    const isWanted = whileNewest('dailyStats', vin)
    await withLoading(
      dailyStatsError,
      async () => {
        const days = await vehicleApi.dailyStats(vin, from, to, browserTimeZone())
        if (isWanted()) dailyStats.value = days
      },
      isWanted,
    )
  }

  // Fetched again with every new status, so answers can overlap: only the latest request's answer
  // is kept. A failure keeps the previous row, and the dashboard falls back to the live reading.
  async function fetchTodayStat(vin: string) {
    const isNewest = todayStatRequests.start()
    if (vin !== todayStatVin) {
      todayStat.value = null
      todayStatVin = vin
    }
    const today = localDateKey(new Date())
    try {
      const days = await vehicleApi.dailyStats(vin, today, today, browserTimeZone())
      if (isNewest()) todayStat.value = days[0] ?? null
    } catch {
      // Not worth an error on the dashboard: its cards still have the live status.
    }
  }

  function applyLiveStatus(snapshot: TelemetrySnapshot) {
    const prev = currentStatus.value

    // Charging complete: was charging, cable still connected, now stopped
    if (
      prev?.isCharging === true &&
      snapshot.isCharging === false &&
      snapshot.chargerConnected === true
    ) {
      chargingJustCompleted.value = true
      nextTick(() => {
        chargingJustCompleted.value = false
      })
    }

    takeStatus(snapshot)
  }

  function notifyTripCompleted() {
    tripJustCompleted.value = true
    nextTick(() => {
      tripJustCompleted.value = false
    })
  }

  function applyCommandResult(result: CommandResult) {
    lastCommandResult.value = result
  }

  async function fetchTrips(vin: string, from?: string, to?: string) {
    const isWanted = whileNewest('trips', vin)
    await withLoading(
      tripsError,
      async () => {
        const list = await vehicleApi.trips(vin, from, to)
        if (isWanted()) trips.value = list
      },
      isWanted,
    )
  }

  async function fetchLatestTrip(vin: string) {
    await withLoading(
      latestTripError,
      async () => {
        const trip = (await vehicleApi.latestTrip(vin)) ?? null
        if (isForAnotherCar(vin)) return
        keepIfUnchanged(latestTrip, trip)
        saveState()
      },
      whileCarShown(vin),
    )
  }

  async function fetchTripSummaries(vin: string, from?: string, to?: string) {
    const isWanted = whileNewest('tripSummaries', vin)
    await withLoading(
      tripSummariesError,
      async () => {
        const summaries = await vehicleApi.tripSummaries(vin, from, to)
        if (isWanted()) tripSummaries.value = summaries
      },
      isWanted,
    )
  }

  // Every view follows one car at a time, so which one is resolved here instead of in each
  // component: the car this browser last followed (utils/lastVin), or the first one when there is
  // none or it is no longer on the account.
  const selectedVin = ref<string | null>(readLastVin())
  const activeVehicle = computed(
    (): Vehicle | null =>
      vehicles.value.find((v) => v.vin === selectedVin.value) ?? vehicles.value[0] ?? null,
  )
  const activeVin = computed((): string | null => activeVehicle.value?.vin ?? null)
  const hasMultipleVehicles = computed(() => vehicles.value.length > 1)
  // Counts the times the user picked another car. Pages are keyed on it, so they mount afresh
  // for the new car; the vehicle list arriving after a sign-in does not count, so a one-car
  // install mounts each page once, as before.
  const switchCount = ref(0)

  // A notification names its car only when there is more than one to tell apart.
  const labelsById = computed(
    () => new Map(vehicleLabels(vehicles.value).map((l) => [l.id, l.label] as const)),
  )
  function carLabelFor(vehicleId: number | null | undefined): string | null {
    if (!hasMultipleVehicles.value || vehicleId == null) return null
    return labelsById.value.get(vehicleId) ?? null
  }

  // The colour is kept per car in the UI settings, but only once there is a second car to tell
  // apart: a one-car install keeps the account-wide colour, exactly as before there was a choice
  // of car, so the login page and the first paint show the same colour as the dashboard. The
  // type override is kept with the car on the server.
  watch(
    [activeVin, hasMultipleVehicles],
    ([vin, several]) => uiSettings.setColorVin(several ? vin : null),
    { immediate: true },
  )

  /**
   * Makes another car the one every view shows. What was loaded for the previous car is dropped
   * at once, so no view shows one car's figures under the other's name while it reloads; the
   * saved copy follows the new car as soon as its answers come in.
   */
  function selectVehicle(vin: string) {
    if (vin === activeVin.value || !vehicles.value.some((v) => v.vin === vin)) return
    selectedVin.value = vin
    rememberVin(vin)
    switchCount.value += 1
    currentStatus.value = null
    vehicleSettings.value = null
    vehicleConfig.value = {}
    dailyStats.value = []
    todayStat.value = null
    todayStatVin = null
    todayStatRequests.drop()
    trips.value = []
    latestTrip.value = null
    liveTrail.value = []
    tripSummaries.value = []
    lastUpdated.value = null
    showingSavedState.value = false
    statusError.value = null
    dailyStatsError.value = null
    tripsError.value = null
    latestTripError.value = null
    tripSummariesError.value = null
  }

  // Detected by the API from the vehicle's reported hardware version, so the rule lives in one
  // place rather than once per client. Unknown until a vehicle has been fetched.
  const detectedVehicleType = computed(
    (): VehicleType => activeVehicle.value?.vehicleType ?? 'unknown',
  )

  // The type set for this car in its settings on the server, or one saved in this account's
  // browser settings before the type moved there. That older one belongs to no car in particular,
  // so it stands only while there is a single car to apply it to.
  const vehicleTypeOverride = computed((): SettableVehicleType | null => {
    const own = activeVehicle.value?.vehicleTypeOverride
    if (own) return own
    const legacy = uiSettings.vehicleTypeOverride
    return legacy !== 'auto' && legacy !== 'unknown' && vehicles.value.length <= 1 ? legacy : null
  })

  // What every view should treat the car as: the user's manual override when set, otherwise
  // the detected type. Defined once here rather than in each view.
  const effectiveVehicleType = computed(
    (): VehicleType => vehicleTypeOverride.value ?? detectedVehicleType.value,
  )

  /** Where the car was last seen, for a map with nothing else to start at; null before a fix. */
  const currentPosition = computed((): [number, number] | null => {
    const status = currentStatus.value
    return status?.latitude != null && status.longitude != null
      ? [status.latitude, status.longitude]
      : null
  })

  // The deployment's answer for how big the traction battery really is, or null when it has not
  // been told. Read alongside the snapshot's own kWh figures in utils/energy.
  const hvBatteryCapacityKwh = computed(
    (): number | null => activeVehicle.value?.hvBatteryCapacityKwh ?? null,
  )

  // How the energy counters read on this car, against the pack size the gateway reports.
  const energyCounterScale = computed((): CounterScale =>
    counterScale(
      effectiveVehicleType.value,
      hvBatteryCapacityKwh.value,
      currentStatus.value?.hvTotalCapacityKwh ?? null,
    ),
  )

  return {
    vehicles,
    vehiclesListed,
    activeVehicle,
    activeVin,
    hasMultipleVehicles,
    switchCount,
    selectVehicle,
    isForAnotherCar,
    whileCarShown,
    carLabelFor,
    currentStatus,
    currentPosition,
    vehicleConfig,
    detectedVehicleType,
    vehicleTypeOverride,
    effectiveVehicleType,
    vehicleSettings,
    hvBatteryCapacityKwh,
    energyCounterScale,
    dailyStats,
    todayStat,
    trips,
    latestTrip,
    liveTrail,
    tripSummaries,
    loading,
    anySending,
    refreshing,
    sendingCommands,
    awaitingAnswer,
    vehiclesError,
    statusError,
    dailyStatsError,
    tripsError,
    latestTripError,
    tripSummariesError,
    lastUpdated,
    showingSavedState,
    tripJustCompleted,
    chargingJustCompleted,
    lastCommandResult,
    fetchVehicles,
    setEquipment,
    fetchSettings,
    saveSettings,
    fetchStatus,
    fetchConfig,
    fetchDailyStats,
    fetchTodayStat,
    fetchTrips,
    fetchLatestTrip,
    fetchTripSummaries,
    applyLiveStatus,
    notifyTripCompleted,
    applyCommandResult,
    markSending,
    clearSending,
    markAwaitingAnswer,
    clearAwaitingAnswer,
  }
})
