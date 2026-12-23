<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import ConnectionModal from './ConnectionModal.vue'
import DataDetailsModal from './DataDetailsModal.vue'
import { useVehicleStore } from '@/stores/vehicle'
import { useRefresh } from '@/composables/useRefresh'
import { useDataFreshness } from '@/composables/useDataFreshness'
import { useConnection } from '@/composables/useConnection'
import {
  carConnectionState,
  menuConnectionState,
  type CarConnection,
  type MenuConnectionState,
} from '@/utils/carConnection'
import { AGING_AFTER_HOURS, STALE_AFTER_HOURS } from '@/utils/dataFreshness'

// The menu's status row: the car's connection, which opens what is known about it; Refresh,
// which asks the car for fresh data; and the info button, which opens when the data was fetched
// and reported, and turns to a warning as the car's last report ages.

const props = defineProps<{
  /** The car's settled availability (useSettledAvailability). */
  available: boolean | null
  gatewaySignedOut: boolean
  /** Whether live updates are connected; null before they were first started. */
  liveUpdates: boolean | null
}>()

const { t } = useI18n()
const vehicleStore = useVehicleStore()
const { canRefresh, refreshing, disabled: refreshDisabled, refresh } = useRefresh()
const { freshness } = useDataFreshness()
const connection = useConnection()

const CAR_TEXT_KEYS: Record<CarConnection['state'], string> = {
  online: 'common.online',
  offline: 'common.offline',
  signedOut: 'vehicle.gatewaySignedOut',
  unknown: 'carStatus.unknown',
}

const car = computed<CarConnection>(() => {
  const state = carConnectionState(props.available, props.gatewaySignedOut)
  return { state, text: t(CAR_TEXT_KEYS[state]) }
})

// The row itself: the car's state, unless the server cannot be reached. The dialog behind it keeps
// the car's last known state, marked as such.
// The button is narrow, so signed out is said in fewer words there, with the full text as its title.
const row = computed<{ state: MenuConnectionState; text: string; title: string; icon: string }>(
  () => {
    const state = menuConnectionState(car.value.state, connection.reachable)
    if (state === 'noServer') {
      const text = t('carStatus.noServer')
      return { state, text, title: text, icon: 'link-slash' }
    }
    const title = car.value.text
    const text = state === 'signedOut' ? t('carStatus.signedOut') : title
    return { state, text, title, icon: 'wifi' }
  },
)

const hasStatus = computed(() => vehicleStore.currentStatus !== null)
const hasData = computed(() => hasStatus.value || vehicleStore.lastUpdated !== null)

const dataLabel = computed(() => {
  if (freshness.value === 'fresh') return t('carStatus.dataDetails')
  const hours = freshness.value === 'stale' ? STALE_AFTER_HOURS : AGING_AFTER_HOURS
  return t('carStatus.dataDetailsStale', { hours })
})

const connectionOpen = ref(false)
const dataOpen = ref(false)
</script>

<template>
  <div v-if="hasData" class="sidebar-status">
    <button
      v-if="hasStatus"
      type="button"
      class="sidebar-action sidebar-connection-btn"
      :class="`sidebar-connection-btn--${row.state}`"
      :aria-label="t('carStatus.connectionLabel', { status: row.text })"
      :title="row.title"
      @click="connectionOpen = true"
    >
      <font-awesome-icon :icon="row.icon" aria-hidden="true" />
      <span class="sidebar-footer__text">{{ row.text }}</span>
    </button>
    <!-- Refresh and the info button are both about the data, so they share one box. -->
    <div class="sidebar-action-group">
      <!-- Without the server no command reaches the car, so Refresh is not offered meanwhile. -->
      <button
        v-if="canRefresh"
        type="button"
        class="sidebar-action sidebar-action--icon sidebar-refresh-btn"
        :disabled="refreshDisabled"
        :aria-label="t('control.refresh')"
        :title="t('control.refresh')"
        @click="refresh"
      >
        <font-awesome-icon icon="rotate" :spin="refreshing" aria-hidden="true" />
      </button>
      <button
        type="button"
        class="sidebar-action sidebar-action--icon sidebar-data-btn"
        :class="`sidebar-data-btn--${freshness}`"
        :aria-label="dataLabel"
        :title="dataLabel"
        @click="dataOpen = true"
      >
        <font-awesome-icon
          :icon="freshness === 'fresh' ? 'circle-info' : 'triangle-exclamation'"
          aria-hidden="true"
        />
      </button>
    </div>
  </div>

  <ConnectionModal
    :open="connectionOpen"
    :car="car"
    :live-updates="liveUpdates"
    @close="connectionOpen = false"
  />
  <DataDetailsModal
    :open="dataOpen"
    :can-refresh="canRefresh"
    :refreshing="refreshing"
    :refresh-disabled="refreshDisabled"
    @close="dataOpen = false"
    @refresh="refresh"
  />
</template>
