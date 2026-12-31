<script setup lang="ts">
import '@/assets/drivers.css'
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import DetailModal from './DetailModal.vue'
import ConfirmButton from './ConfirmButton.vue'
import SettingsToggle from './SettingsToggle.vue'
import { useDriversStore } from '@/stores/drivers'
import {
  DRIVER_NAME_MAX_LENGTH,
  MAX_DRIVER_PHONES,
  MAX_DRIVERS,
  type DriverPhone,
  type VehicleDriver,
  type VehicleDriverChange,
} from '@/services/driversApi'
import { phoneLabel } from '@/utils/drivers'
import { formatDateTime } from '@/utils/format'
import { useErrorMessage } from '@/composables/useErrorMessage'

// The people who drive the car, each known by the phones they carry: a trip one driver's phone
// travelled in shows they drove it, and with two drivers' phones on board the trip log asks.
const props = defineProps<{ open: boolean; vin: string | null }>()
const emit = defineEmits<{ close: [] }>()

const { t } = useI18n()
const store = useDriversStore()
const errorMessage = useErrorMessage()

interface Draft {
  id?: number
  name: string
  trackerIds: string[]
}
const draft = ref<Draft | null>(null)
const lastChange = ref<VehicleDriverChange | null>(null)

watch(
  () => props.open,
  (open) => {
    if (open && props.vin) void store.fetchDrivers(props.vin)
    if (!open) lastChange.value = null
  },
  { immediate: true },
)

const title = computed(() =>
  draft.value
    ? t(draft.value.id === undefined ? 'drivers.add' : 'drivers.edit')
    : t('drivers.title'),
)

function phoneCount(driver: VehicleDriver) {
  return t('drivers.phones', driver.trackerIds.length)
}

// A phone is carried by one driver: another driver's phones are left out of the choice.
const offered = computed<DriverPhone[]>(() => {
  const current = draft.value
  if (!current) return []
  const taken = new Set(
    store.drivers.filter((d) => d.id !== current.id).flatMap((d) => d.trackerIds),
  )
  return store.phones.filter((phone) => !taken.has(phone.trackerId))
})

function lastSeen(phone: DriverPhone) {
  return phone.lastSeenAt
    ? t('drivers.lastSeen', { at: formatDateTime(phone.lastSeenAt) })
    : t('drivers.linkedTracker')
}

function carries(trackerId: string) {
  return draft.value?.trackerIds.includes(trackerId) ?? false
}

function setCarries(trackerId: string, on: boolean) {
  const current = draft.value
  if (!current) return
  const others = current.trackerIds.filter((id) => id !== trackerId)
  current.trackerIds = on ? [...others, trackerId] : others
}

const full = computed(() => (draft.value?.trackerIds.length ?? 0) >= MAX_DRIVER_PHONES)
const canSave = computed(() => !!draft.value && draft.value.name.trim() !== '')

function add() {
  lastChange.value = null
  draft.value = { name: '', trackerIds: [] }
}

function edit(driver: VehicleDriver) {
  lastChange.value = null
  draft.value = { id: driver.id, name: driver.name, trackerIds: [...driver.trackerIds] }
}

const changeText = computed(() => {
  const change = lastChange.value
  if (!change) return null
  return change.relabelled > 0 ? t('drivers.relabelled', change.relabelled) : t('drivers.noChange')
})

function done(change: VehicleDriverChange | null) {
  if (!change) return
  lastChange.value = change
  draft.value = null
}

async function save() {
  if (!props.vin || !draft.value || !canSave.value) return
  const { id, name, trackerIds } = draft.value
  done(await store.saveDriver(props.vin, { name: name.trim(), trackerIds }, id))
}

async function remove() {
  const id = draft.value?.id
  if (!props.vin || id === undefined) return
  done(await store.removeDriver(props.vin, id))
}

function close() {
  draft.value = null
  emit('close')
}
</script>

<template>
  <DetailModal :open="open" :title="title" @close="close">
    <template v-if="!draft">
      <p class="text-muted text-sm drivers__intro">{{ t('drivers.intro') }}</p>
      <p class="text-muted text-sm drivers__intro">{{ t('drivers.unknownHint') }}</p>

      <p v-if="changeText" class="text-sm drivers__change" role="status">
        <font-awesome-icon icon="check" />{{ changeText }}
      </p>

      <p v-if="store.loadError" class="text-danger text-sm" role="alert">
        {{ errorMessage(store.loadError) }}
      </p>
      <p v-else-if="!store.loading && store.drivers.length === 0" class="text-sm text-muted">
        {{ t('drivers.empty') }}
      </p>
      <div v-if="store.drivers.length > 0" class="detail-list">
        <button
          v-for="driver in store.drivers"
          :key="driver.id"
          type="button"
          class="detail-list__item detail-list__item--link"
          :aria-label="t('drivers.editDriver', { name: driver.name })"
          @click="edit(driver)"
        >
          <font-awesome-icon icon="user" class="detail-list__item-icon" />
          <span class="detail-list__item-value">{{ driver.name }}</span>
          <span class="detail-list__item-sep">-</span>
          <span class="detail-list__item-label">{{ phoneCount(driver) }}</span>
        </button>
      </div>
    </template>

    <form v-else class="form-stack" @submit.prevent="save">
      <div class="form-group">
        <label for="driver-name">{{ t('drivers.name') }}</label>
        <input
          id="driver-name"
          v-model="draft.name"
          type="text"
          class="form-control"
          required
          :maxlength="DRIVER_NAME_MAX_LENGTH"
          :placeholder="t('drivers.namePlaceholder')"
        />
      </div>

      <div class="form-group">
        <span class="settings-toggle__label">{{ t('drivers.phonesLabel') }}</span>
        <p class="text-xs text-muted">{{ t('drivers.phonesHint') }}</p>
        <p v-if="offered.length === 0" class="text-sm text-muted">{{ t('drivers.noPhones') }}</p>
        <SettingsToggle
          v-for="(phone, index) in offered"
          :key="phone.trackerId"
          :model-value="carries(phone.trackerId)"
          :input-id="`driver-phone-${index}`"
          icon="mobile-screen"
          :label="phoneLabel(phone.trackerId, t)"
          :desc="lastSeen(phone)"
          :disabled="full && !carries(phone.trackerId)"
          @update:model-value="setCarries(phone.trackerId, $event === true)"
        />
      </div>
    </form>

    <p v-if="store.actionError" class="text-danger text-sm" role="alert">
      {{ errorMessage(store.actionError) }}
    </p>

    <template #footer>
      <button
        v-if="!draft"
        type="button"
        class="btn btn-outline-secondary"
        :disabled="store.loadError !== null || store.drivers.length >= MAX_DRIVERS"
        @click="add"
      >
        <font-awesome-icon icon="user" />{{ t('drivers.add') }}
      </button>
      <template v-else>
        <ConfirmButton
          v-if="draft.id !== undefined"
          class="btn-outline-secondary me-auto"
          :disabled="store.loading"
          icon="trash"
          :label="t('drivers.remove')"
          :confirm-label="t('drivers.confirmRemove')"
          :confirm-hint="t('drivers.removeHint')"
          @confirm="remove"
        />
        <button type="button" class="btn btn-outline-secondary" @click="draft = null">
          {{ t('common.cancel') }}
        </button>
        <button
          type="button"
          class="btn btn-primary"
          :disabled="store.loading || !canSave"
          @click="save"
        >
          {{ t('drivers.save') }}
        </button>
      </template>
    </template>
  </DetailModal>
</template>
