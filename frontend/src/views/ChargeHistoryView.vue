<script setup lang="ts">
import '@/assets/listDetail.css'
import '@/assets/chargeHistory.css'
import { computed, onMounted, ref, useTemplateRef, watch } from 'vue'
import { storeToRefs } from 'pinia'
import { useI18n } from 'vue-i18n'
import { useRouter } from 'vue-router'
import { useVehicleStore } from '@/stores/vehicle'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { vehicleApi, type ChargeSession } from '@/services/vehicleApi'
import { mayPlugIn } from '@/utils/vehicleType'
import { energyGainedKwh, type ChargeEnergyContext } from '@/utils/chargeSessions'
import {
  CHARGE_HISTORY_PERIOD,
  formatPeriodRange,
  periodQuery,
  resolvePeriod,
} from '@/utils/period'
import { formatNumber } from '@/utils/format'
import { newestRequest } from '@/utils/newestRequest'
import { formatDurationMs } from '@/utils/tripRows'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { useReconnect } from '@/composables/useReconnect'
import { useInfiniteScroll } from '@/composables/useInfiniteScroll'
import { useListDetail } from '@/composables/useListDetail'
import { useChargePower } from '@/composables/useChargePower'
import { useRoomBelow } from '@/composables/useRoomBelow'
import ViewHeader from '@/components/ViewHeader.vue'
import StatusCard from '@/components/StatusCard.vue'
import CardInfoWrap from '@/components/CardInfoWrap.vue'
import ChargeSessionItem from '@/components/ChargeSessionItem.vue'
import ChargeSessionDetail from '@/components/ChargeSessionDetail.vue'
import DetailModal from '@/components/DetailModal.vue'
import PeriodFilterPanel from '@/components/PeriodFilterPanel.vue'

const { t } = useI18n()
const router = useRouter()
const vehicleStore = useVehicleStore()
const errorMessage = useErrorMessage()
const sessions = ref<ChargeSession[]>([])
const loading = ref(false)
const loadError = ref<unknown>(null)
// Kept in the settings, as the map's period is, so the page comes back on the one it was left on.
const { chargeHistoryPeriod } = storeToRefs(useUiSettingsStore())
const period = computed(() =>
  resolvePeriod(chargeHistoryPeriod.value, new Date(), CHARGE_HISTORY_PERIOD.maxDays),
)

const vin = computed(() => vehicleStore.activeVin)
const energyContext = computed((): ChargeEnergyContext => ({
  vehicleType: vehicleStore.effectiveVehicleType,
  configuredCapacityKwh: vehicleStore.hvBatteryCapacityKwh,
}))

// The period's totals, as the trip log totals its trips. The energy only where the car reports kWh
// worth adding up, the time only over sessions that have ended.
const totalEnergy = computed(() => {
  const known = sessions.value
    .map((session) => energyGainedKwh(session, energyContext.value))
    .filter((kwh): kwh is number => kwh !== null)
  return known.length > 0 ? known.reduce((sum, kwh) => sum + kwh, 0) : null
})

const totalTime = computed(() => {
  const ms = sessions.value.reduce(
    (sum, { startedAt, endedAt }) =>
      endedAt ? sum + new Date(endedAt).getTime() - new Date(startedAt).getTime() : sum,
    0,
  )
  return ms > 0 ? formatDurationMs(ms, t) : null
})

// The rows are added as the list scrolls; the totals and the detail work on every session.
const PAGE_SIZE = 30
const {
  displayItems: displaySessions,
  sentinelRef,
  reset: resetList,
} = useInfiniteScroll(sessions, PAGE_SIZE)

// ── The session shown in detail ───────────────────────────

// Beside the list on a desktop, where a session is always shown: the newest until another is
// picked. In a dialog on a narrower one, once a session is picked.
const {
  wide,
  selected,
  inDialog,
  pick,
  clear: closeDetail,
} = useListDetail(
  (startedAt: string) => sessions.value.find((session) => session.startedAt === startedAt),
  () => sessions.value[0],
)

const power = useChargePower(vin, selected)

// The panel starts below the totals, so it is kept from reaching past the bottom of the window
// until the page scrolls it up; what does not fit scrolls inside it.
useRoomBelow(useTemplateRef<HTMLElement>('detailPanel'))

// What the detail shows, the same beside the list and in the dialog. The sessions are newest
// first, so the one before a session is the next in the list.
const detail = computed(() => {
  const session = selected.value
  if (!session) return null
  const index = sessions.value.indexOf(session)
  return {
    session,
    previous: sessions.value[index + 1] ?? null,
    energyContext: energyContext.value,
    powerPoints: power.points.value,
    powerLoading: power.loading.value,
    powerError: power.error.value,
  }
})

// A plain hybrid never charges from a plug. The menu leaves the page out for one; someone who
// opens its address anyway lands on the dashboard.
const charges = computed(() => mayPlugIn(vehicleStore.effectiveVehicleType))

// Only the newest load counts: a longer period's answer, the slower one, must not land on the
// shorter one picked meanwhile.
const loads = newestRequest()

async function load(): Promise<void> {
  const isNewest = loads.start()
  loading.value = true
  loadError.value = null
  try {
    await vehicleStore.fetchVehicles()
    if (vehicleStore.vehiclesError) throw vehicleStore.vehiclesError
    if (!charges.value) {
      await router.replace({ name: 'dashboard' })
      return
    }
    // A period ending today asks up to now, so a session still charging is listed.
    const { fromIso, toIso } = periodQuery(period.value)
    const listed = vin.value
      ? await vehicleApi.chargeSessions(vin.value, fromIso, toIso ?? new Date().toISOString())
      : []
    if (isNewest()) sessions.value = listed
  } catch (error) {
    if (isNewest()) loadError.value = error
  } finally {
    if (isNewest()) loading.value = false
  }
}

// Another period or car lists other sessions: the newest of those, not one picked before.
function reload() {
  closeDetail()
  resetList()
  void load()
}

onMounted(load)
// Back from offline: the server's sessions replace the saved ones.
useReconnect(load)
watch(() => `${period.value.first.getTime()}-${period.value.last.getTime()}`, reload)
// The first load sets the active car itself; only switching to another one loads again.
watch(vin, (now, before) => {
  if (before) reload()
})
watch(charges, (now) => {
  if (!now) void router.replace({ name: 'dashboard' })
})
</script>

<template>
  <div class="view-container">
    <ViewHeader
      :title="t('chargeHistory.title')"
      :caption="formatPeriodRange(period)"
      :subtitle="t('chargeHistory.subtitle')"
    >
      <template #actions>
        <PeriodFilterPanel
          v-model="chargeHistoryPeriod"
          :options="CHARGE_HISTORY_PERIOD"
          :desc="t('chargeHistory.periodDesc')"
        />
      </template>
    </ViewHeader>

    <div v-if="sessions.length > 0" class="status-grid charge-history-totals">
      <CardInfoWrap
        :title="t('chargeHistory.sessions')"
        :description="t('chargeHistory.cardDesc.sessions')"
      >
        <StatusCard
          icon="plug-circle-bolt"
          :label="t('chargeHistory.sessions')"
          :value="sessions.length"
        />
      </CardInfoWrap>
      <CardInfoWrap
        v-if="totalEnergy !== null"
        :title="t('chargeHistory.batteryEnergyGained')"
        :description="t('chargeHistory.cardDesc.batteryEnergyGained')"
      >
        <StatusCard
          icon="bolt"
          :label="t('chargeHistory.batteryEnergyGained')"
          :value="formatNumber(totalEnergy, 1)"
          unit="kWh"
        />
      </CardInfoWrap>
      <CardInfoWrap
        v-if="totalTime"
        :title="t('chargeHistory.timeCharging')"
        :description="t('chargeHistory.cardDesc.timeCharging')"
      >
        <StatusCard icon="clock" :label="t('chargeHistory.timeCharging')" :value="totalTime" />
      </CardInfoWrap>
    </div>

    <div v-if="loadError" class="empty-state text-danger" role="alert">
      <p>{{ errorMessage(loadError) }}</p>
      <button
        type="button"
        class="btn btn-outline-secondary btn-sm"
        :disabled="loading"
        @click="load"
      >
        {{ t('common.retry') }}
      </button>
    </div>
    <div v-else-if="loading && sessions.length === 0" class="empty-state" aria-live="polite">
      {{ t('common.loading') }}
    </div>
    <div v-else-if="sessions.length === 0" class="empty-state">
      {{ t('chargeHistory.empty') }}
    </div>
    <div v-else class="list-detail">
      <ol class="list-detail__list charge-history-list">
        <ChargeSessionItem
          v-for="session in displaySessions"
          :key="session.startedAt"
          :session="session"
          :energy-context="energyContext"
          :selected="selected === session"
          @select="pick(session.startedAt)"
        />
        <li ref="sentinelRef" class="list-detail__end" aria-hidden="true" />
      </ol>

      <aside
        v-if="wide && detail"
        ref="detailPanel"
        class="list-detail__panel"
        :aria-label="t('chargeHistory.session')"
      >
        <ChargeSessionDetail v-bind="detail" @retry="power.retry" />
      </aside>
    </div>

    <DetailModal :open="inDialog" :title="t('chargeHistory.session')" wide @close="closeDetail">
      <ChargeSessionDetail v-if="inDialog && detail" v-bind="detail" @retry="power.retry" />
    </DetailModal>
  </div>
</template>
