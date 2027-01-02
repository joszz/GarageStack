<script setup lang="ts">
import { computed, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import DetailModal from './DetailModal.vue'
import DetailListItem from './DetailListItem.vue'
import StatusBadge from './StatusBadge.vue'
import { useVehicleStore } from '@/stores/vehicle'
import { useConnection } from '@/composables/useConnection'
import { useGatewayStatus } from '@/composables/useGatewayStatus'
import { usePhoneGpsStatus } from '@/composables/usePhoneGpsStatus'
import { useDataFreshness } from '@/composables/useDataFreshness'
import type { CarConnection } from '@/utils/carConnection'
import type { BadgeVariant } from '@/utils/levels'
import { TROUBLESHOOTING_URL } from '@/utils/projectLinks'

// What the menu's Online button opens: the car's own state, when it was last online, and the
// links between it and this page (the MG account, the server, live updates), any of which
// failing also stops new data.

const props = defineProps<{
  open: boolean
  car: CarConnection
  /** Whether live updates are connected; null before they were first started. */
  liveUpdates: boolean | null
}>()
const emit = defineEmits<{ (e: 'close'): void }>()

const { t } = useI18n()
const vehicleStore = useVehicleStore()
const connection = useConnection()
const gateway = useGatewayStatus()
const phoneGps = usePhoneGpsStatus()
const { describeTime } = useDataFreshness()

watch(
  () => props.open,
  (open) => {
    if (open) void phoneGps.refresh()
  },
  { immediate: true },
)

const CAR_BADGES: Record<CarConnection['state'], BadgeVariant> = {
  online: 'success',
  offline: 'danger',
  signedOut: 'danger',
  unknown: 'secondary',
}

// The gateway's stamp on its last poll that reached the car: when it was last online.
const lastOnline = computed(() => describeTime(vehicleStore.currentStatus?.lastVehicleStateAt))

// Without the server nothing new arrives: the car and its MG account show what this page last
// heard, in grey, as not current.
const carBadge = computed<BadgeVariant>(() =>
  connection.reachable ? CAR_BADGES[props.car.state] : 'secondary',
)

const carHint = computed(() => {
  if (!connection.reachable) return t('carStatus.noServerHint')
  if (props.car.state === 'signedOut') return t('vehicle.gatewaySignedOutHint')
  if (props.car.state === 'offline') return t('carStatus.offlineHint')
  return null
})

const gatewayRow = computed<{ text: string; badge: BadgeVariant }>(() => {
  const current = connection.reachable
  if (gateway.signedIn.value === true) {
    return { text: t('carStatus.signedIn'), badge: current ? 'success' : 'secondary' }
  }
  if (gateway.signedIn.value === false) {
    return { text: t('vehicle.gatewaySignedOut'), badge: current ? 'danger' : 'secondary' }
  }
  return { text: t('carStatus.notKnown'), badge: 'secondary' }
})
</script>

<template>
  <DetailModal :title="t('carStatus.connectionTitle')" :open="open" @close="emit('close')">
    <section class="detail-modal__section">
      <div class="detail-modal__section-title">{{ t('carStatus.carSection') }}</div>
      <div class="detail-list">
        <DetailListItem icon="wifi" :label="t('carStatus.status')">
          <template #value>
            <StatusBadge :variant="carBadge">{{ car.text }}</StatusBadge>
          </template>
        </DetailListItem>
        <DetailListItem
          v-if="lastOnline"
          icon="clock"
          :label="t('carStatus.lastOnline')"
          :value="lastOnline"
        />
      </div>
      <p v-if="carHint" class="detail-modal__hint">{{ carHint }}</p>
    </section>

    <section class="detail-modal__section">
      <div class="detail-modal__section-title">{{ t('carStatus.linksSection') }}</div>
      <div class="detail-list">
        <DetailListItem icon="key" :label="t('carStatus.gateway')">
          <template #value>
            <StatusBadge :variant="gatewayRow.badge">{{ gatewayRow.text }}</StatusBadge>
          </template>
        </DetailListItem>
        <DetailListItem icon="server" :label="t('carStatus.server')">
          <template #value>
            <StatusBadge :variant="connection.reachable ? 'success' : 'danger'">{{
              connection.reachable ? t('carStatus.reachable') : t('carStatus.unreachable')
            }}</StatusBadge>
          </template>
        </DetailListItem>
        <DetailListItem v-if="liveUpdates !== null" icon="link" :label="t('carStatus.liveUpdates')">
          <template #value>
            <StatusBadge :variant="liveUpdates ? 'success' : 'warning'">{{
              liveUpdates ? t('carStatus.connected') : t('carStatus.paused')
            }}</StatusBadge>
          </template>
        </DetailListItem>
        <!-- Only while it stands still: most servers do not use it. -->
        <DetailListItem
          v-if="phoneGps.paused.value"
          icon="location-dot"
          :label="t('dawarich.title')"
        >
          <template #value>
            <StatusBadge variant="warning">{{ t('carStatus.paused') }}</StatusBadge>
          </template>
        </DetailListItem>
      </div>
      <p v-if="phoneGps.paused.value" class="detail-modal__hint">{{ phoneGps.message.value }}</p>
      <p class="detail-modal__hint">
        {{ t('carStatus.linksHint') }}
        <a :href="TROUBLESHOOTING_URL" target="_blank" rel="noopener">{{
          t('common.troubleshooting')
        }}</a>
      </p>
    </section>
  </DetailModal>
</template>
