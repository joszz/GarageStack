<script setup lang="ts">
import { ref, computed, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import ExpandableStatusCard from './ExpandableStatusCard.vue'
import DetailListItem from './DetailListItem.vue'
import CommandButton from './CommandButton.vue'
import CommandFeedback from './CommandFeedback.vue'
import { useVehicleCommand } from '@/composables/useVehicleCommand'
import { useConnection } from '@/composables/useConnection'
import { useBooleanStatusList } from '@/composables/useBooleanStatusList'

const { t } = useI18n()

const props = defineProps<{
  vin: string | null
  isLocked: boolean | null
  driverDoorOpen: boolean | null
  passengerDoorOpen: boolean | null
  rearLeftDoorOpen: boolean | null
  rearRightDoorOpen: boolean | null
  bonnetOpen: boolean | null
  trunkOpen: boolean | null
  /** The user said the car has a power tailgate: offer open and close instead of unlatching. */
  hasPowerTailgate?: boolean
}>()

const { sending, lastResult, isPending, pendingState, send } = useVehicleCommand()
// Without the server no command reaches the car: the controls are hidden meanwhile.
const connection = useConnection()
const canSend = computed(() => connection.reachable)

const localLocked = ref<boolean | null>(null)
const effectiveLocked = computed(() => localLocked.value ?? props.isLocked)

watch(
  () => props.isLocked,
  () => {
    localLocked.value = null
  },
)

const doorList = useBooleanStatusList(() => [
  {
    key: 'driver',
    label: t('vehicle.doors_detail.driver'),
    icon: 'door-open',
    open: props.driverDoorOpen,
  },
  {
    key: 'passenger',
    label: t('vehicle.doors_detail.passenger'),
    icon: 'door-open',
    open: props.passengerDoorOpen,
  },
  {
    key: 'rearLeft',
    label: t('vehicle.doors_detail.rearLeft'),
    icon: 'door-open',
    open: props.rearLeftDoorOpen,
  },
  {
    key: 'rearRight',
    label: t('vehicle.doors_detail.rearRight'),
    icon: 'door-open',
    open: props.rearRightDoorOpen,
  },
  {
    key: 'bonnet',
    label: t('vehicle.doors_detail.bonnet'),
    icon: 'car-burst',
    open: props.bonnetOpen,
  },
  { key: 'boot', label: t('vehicle.doors_detail.boot'), icon: 'car-rear', open: props.trunkOpen },
])

const openDoors = computed(() => doorList.value.filter((d) => d.open))

const summary = computed((): string | null => {
  if (effectiveLocked.value === null && doorList.value.length === 0) return null
  if (openDoors.value.length > 0) return t('vehicle.doorsOpen')
  if (effectiveLocked.value === true) return t('vehicle.locked')
  if (doorList.value.length > 0) return t('vehicle.doorsClosed')
  return effectiveLocked.value !== null
    ? effectiveLocked.value
      ? t('vehicle.locked')
      : t('vehicle.unlocked')
    : null
})

const variant = computed(() => {
  if (openDoors.value.length > 0) return 'danger' as const
  if (effectiveLocked.value === true) return 'success' as const
  if (doorList.value.length > 0) return 'warning' as const
  return undefined
})

async function handleLockToggle() {
  if (isPending('lock')) return
  const newLocked = !effectiveLocked.value
  // Shown as the car's new state only once the car carried it out: a request that merely reached
  // the server says nothing yet about whether the doors are locked.
  await send(props.vin, 'lock', newLocked ? 'True' : 'False', {
    isConfirmed: (s) => s.isLocked === newLocked,
    onAccepted: () => {
      localLocked.value = newLocked
    },
  })
}

// Without a power tailgate the gateway can only unlatch the boot, never close it, so that is
// offered only while the car reports the boot shut.
const canOpenBoot = computed(() => !props.hasPowerTailgate && props.trunkOpen === false)

// With one, the boot moves either way: the button offers the opposite of what the car reports.
// The row stays while a move is pending, whatever the car reports meanwhile.
const tailgateAction = computed((): 'open' | 'close' | null => {
  if (!props.hasPowerTailgate || props.trunkOpen === null) return null
  return props.trunkOpen ? 'close' : 'open'
})
const showTailgate = computed(
  () => !!props.hasPowerTailgate && (tailgateAction.value !== null || isPending('power-tailgate')),
)

const hasControls = computed(
  () => canSend.value && (props.isLocked !== null || canOpenBoot.value || showTailgate.value),
)

function openBoot() {
  send(props.vin, 'boot', 'false', { isConfirmed: (s) => s.trunkOpen === true })
}

function moveTailgate() {
  const action = tailgateAction.value
  if (!action) return
  send(props.vin, 'power-tailgate', action, {
    isConfirmed: (s) => s.trunkOpen === (action === 'open'),
  })
}
</script>

<template>
  <ExpandableStatusCard
    v-if="summary !== null"
    :icon="effectiveLocked === false ? 'lock-open' : 'lock'"
    :title="t('vehicle.doors')"
    :value="summary"
    :variant="variant"
  >
    <div v-if="hasControls" class="detail-list">
      <div v-if="isLocked !== null" class="detail-list__item detail-list__item--control">
        <font-awesome-icon
          :icon="effectiveLocked ? 'lock' : 'lock-open'"
          class="detail-list__item-icon"
        />
        <span class="detail-list__item-label">{{ t('control.lockDoors') }}</span>
        <CommandButton
          class="btn-sm"
          :class="
            isPending('lock')
              ? 'btn-outline-secondary'
              : effectiveLocked
                ? 'btn-outline-warning'
                : 'btn-success'
          "
          :pending="isPending('lock')"
          :sending="sending === 'lock'"
          :disabled="!vin"
          :icon="effectiveLocked ? 'lock-open' : 'lock'"
          :label="effectiveLocked ? t('control.unlock') : t('control.lock')"
          :confirm-label="effectiveLocked ? t('control.confirmUnlock') : undefined"
          @click="handleLockToggle"
        />
      </div>
      <CommandFeedback command="lock" :pending="pendingState('lock')" :last-result="lastResult" />
      <template v-if="canOpenBoot || isPending('boot')">
        <div class="detail-list__item detail-list__item--control">
          <font-awesome-icon icon="car-rear" class="detail-list__item-icon" />
          <span class="detail-list__item-label">{{ t('vehicle.doors_detail.boot') }}</span>
          <CommandButton
            class="btn-sm btn-outline-secondary"
            :pending="isPending('boot')"
            :sending="sending === 'boot'"
            :disabled="!vin"
            icon="car-rear"
            :label="t('control.openBoot')"
            :confirm-label="t('control.confirmOpenBoot')"
            @click="openBoot"
          />
        </div>
        <CommandFeedback command="boot" :pending="pendingState('boot')" :last-result="lastResult" />
      </template>
      <template v-if="showTailgate">
        <div class="detail-list__item detail-list__item--control">
          <font-awesome-icon icon="car-rear" class="detail-list__item-icon" />
          <span class="detail-list__item-label">{{ t('vehicle.doors_detail.boot') }}</span>
          <CommandButton
            class="btn-sm btn-outline-secondary"
            :pending="isPending('power-tailgate')"
            :sending="sending === 'power-tailgate'"
            :disabled="!vin"
            icon="car-rear"
            :label="
              tailgateAction === 'open' ? t('control.openTailgate') : t('control.closeTailgate')
            "
            :confirm-label="
              tailgateAction === 'open'
                ? t('control.confirmOpenTailgate')
                : t('control.confirmCloseTailgate')
            "
            @click="moveTailgate"
          />
        </div>
        <CommandFeedback
          command="power-tailgate"
          :pending="pendingState('power-tailgate')"
          :last-result="lastResult"
        />
      </template>
    </div>

    <div v-if="doorList.length > 0" class="detail-list" :class="hasControls ? 'mt-3' : ''">
      <DetailListItem
        v-for="door in doorList"
        :key="door.key"
        :icon="door.icon"
        :value="door.open ? t('common.open') : t('common.closed')"
        :label="door.label"
        :alert="door.open"
      />
    </div>
  </ExpandableStatusCard>
</template>
