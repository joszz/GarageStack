<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import DetailModal from './DetailModal.vue'
import DetailListItem from './DetailListItem.vue'
import { useVehicleStore } from '@/stores/vehicle'
import { useDataFreshness } from '@/composables/useDataFreshness'
import { AGING_AFTER_HOURS, STALE_AFTER_HOURS } from '@/utils/dataFreshness'

// What the menu's info button opens: when this app fetched the data and when the car reported
// it, how old that is and why, and a way to ask the car for fresh data. The refresh itself is the
// menu's (SidebarStatus), so its icon there turns along with the one here.

defineProps<{
  open: boolean
  canRefresh: boolean
  refreshing: boolean
  refreshDisabled: boolean
}>()
const emit = defineEmits<{ (e: 'close'): void; (e: 'refresh'): void }>()

const { t } = useI18n()
const vehicleStore = useVehicleStore()
const { reportedAt, freshness, describeTime } = useDataFreshness()

const fetched = computed(() => describeTime(vehicleStore.lastUpdated))
const reported = computed(() => describeTime(reportedAt.value))

// The car reports its state and its charging apart, and they can be far apart (a car that
// never sends charge data, a charge poll that failed): both, when there are both.
const stamps = computed(() => {
  const status = vehicleStore.currentStatus
  if (!status?.lastVehicleStateAt || !status.lastChargeStateAt) return null
  return {
    vehicle: describeTime(status.lastVehicleStateAt),
    charge: describeTime(status.lastChargeStateAt),
  }
})

const staleWarning = computed(() => {
  if (freshness.value === 'fresh') return null
  const hours = freshness.value === 'stale' ? STALE_AFTER_HOURS : AGING_AFTER_HOURS
  return t('carStatus.staleWarning', { hours })
})
</script>

<template>
  <DetailModal :title="t('carStatus.dataTitle')" :open="open" @close="emit('close')">
    <div class="detail-list">
      <DetailListItem
        v-if="fetched"
        icon="rotate"
        :label="t('carStatus.fetched')"
        :value="fetched"
      />
      <DetailListItem
        v-if="reported"
        icon="car"
        :label="t('carStatus.reported')"
        :value="reported"
        :alert="freshness !== 'fresh'"
      />
      <template v-if="stamps">
        <DetailListItem
          icon="car-side"
          :label="t('carStatus.vehicleState')"
          :value="stamps.vehicle"
        />
        <DetailListItem icon="plug" :label="t('carStatus.chargeState')" :value="stamps.charge" />
      </template>
    </div>
    <p
      v-if="staleWarning"
      class="detail-modal__hint"
      :class="`detail-modal__hint--${freshness}`"
      role="status"
    >
      {{ staleWarning }}
    </p>
    <p class="detail-modal__hint">{{ t('carStatus.pollingHint') }}</p>

    <template v-if="canRefresh" #footer>
      <button
        type="button"
        class="btn btn-primary"
        :disabled="refreshDisabled"
        @click="emit('refresh')"
      >
        <font-awesome-icon icon="rotate" :spin="refreshing" aria-hidden="true" />
        {{ t('carStatus.refreshNow') }}
      </button>
    </template>
  </DetailModal>
</template>
