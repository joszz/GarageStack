<script setup lang="ts">
import '@/assets/notifications.css'
import { ref, computed, watch, nextTick, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import DetailModal from './DetailModal.vue'
import SettingsTabs from './SettingsTabs.vue'
import ConfirmButton from './ConfirmButton.vue'
import type { AppNotification } from '@/services/notificationsApi'
import { useInfiniteScroll } from '@/composables/useInfiniteScroll'
import { useRelativeTime } from '@/composables/useRelativeTime'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { useConnection } from '@/composables/useConnection'
import { useVehicleStore } from '@/stores/vehicle'
import { scrollParent } from '@/utils/viewport'
import { vehicleLabels } from '@/utils/vehicleLabels'
import { notificationCategoryId, shownForCar } from '@/utils/notificationCategories'

const PAGE_SIZE = 10

// With more than one car on the account, each notification says which car it is about.
const vehicleStore = useVehicleStore()

const CATEGORY_ICONS: Record<string, string[]> = {
  'low-tyre': ['fas', 'circle-exclamation'],
  'high-tyre': ['fas', 'circle-exclamation'],
  'slow-puncture': ['fas', 'arrow-trend-down'],
  'low-ev': ['fas', 'battery-quarter'],
  'charging-complete': ['fas', 'plug-circle-check'],
  'charging-interrupted': ['fas', 'plug-circle-exclamation'],
  'not-plugged-in': ['fas', 'plug'],
  'charge-for-departure': ['fas', 'plug-circle-bolt'],
  'engine-start': ['fas', 'car'],
  'unlocked-parked': ['fas', 'lock-open'],
  'auto-locked': ['fas', 'lock'],
  'doors-open-parked': ['fas', 'door-open'],
  'windows-open-parked': ['fas', 'wind'],
  'rain-windows-open': ['fas', 'cloud-rain'],
  'frost-warning': ['fas', 'snowflake'],
  'unknown-driver': ['fas', 'user-slash'],
  'moved-parked': ['fas', 'truck-pickup'],
  'vehicle-message': ['fas', 'message'],
  'climate-schedule-soon': ['fas', 'calendar-days'],
  'climate-schedule': ['fas', 'calendar-days'],
  'climate-run': ['fas', 'clock'],
  'low-12v': ['fas', 'car-battery'],
  'low-fuel': ['fas', 'gas-pump'],
  'gateway-login': ['fas', 'triangle-exclamation'],
  'data-stale': ['fas', 'clock'],
  'place-arrival': ['fas', 'house'],
  'place-departure': ['fas', 'arrow-right-from-bracket'],
  'favourite-route': ['fas', 'route'],
  'weekly-summary': ['fas', 'chart-line'],
  'monthly-summary': ['fas', 'chart-line'],
}

function categoryIcon(category: string | null): string[] {
  if (category?.startsWith('maintenance-')) return ['fas', 'screwdriver-wrench']
  if (category?.startsWith('reminder-')) return ['fas', 'note-sticky']
  if (category?.startsWith('rdw-')) return ['fas', 'clipboard-check']
  if (category?.startsWith('tyre-season-')) return ['fas', 'temperature-half']
  // By type, since some name what they are about too: climate-run-ending, climate-schedule-soon-4-...
  return CATEGORY_ICONS[notificationCategoryId(category) ?? ''] ?? ['fas', 'bell']
}

const props = defineProps<{
  open: boolean
  notifications: AppNotification[]
  loading: boolean
  /** Why the list could not be loaded; the panel then offers to try again. */
  fetchError?: Error | null
  actionError?: Error | null
}>()

const emit = defineEmits<{
  (e: 'close'): void
  (e: 'archive', id: number): void
  (e: 'delete', id: number): void
  /** Every notification (null), or what the list shows for one car: its own and the account's. */
  (e: 'archiveAll', vehicleId: number | null): void
  (e: 'deleteAll', vehicleId: number | null): void
  (e: 'retry'): void
}>()

const { t } = useI18n()
// Archiving and deleting need the server: without it the notifications are only read.
const connection = useConnection()
const errorMessage = useErrorMessage()
const { relativeTime } = useRelativeTime()
const id = useId()

type NotificationTab = 'active' | 'archived'

// The settings dialog's row of tabs, one list each.
const tabs = computed(() => [
  { id: 'active' as const, icon: 'bell', label: t('notifications.active') },
  { id: 'archived' as const, icon: 'box-archive', label: t('notifications.archived') },
])
const activeTab = ref<NotificationTab>('active')

// With two or more cars the list can show one car: its notifications and those about no car,
// such as the MG sign-in failing. With one car there is nothing to choose, and none is in force
// whatever was chosen before, so a one-car account always sees every notification.
const ALL_CARS = 'all'
const carChoice = ref<string>(ALL_CARS)
// A list to pick from, as in the settings' notification types: MG's names for its cars run to
// "MG4 EV URBAN 2025 BLACK PEARL", and a chip each would stack them up on a phone.
const carOptions = computed((): { value: string; label: string }[] => [
  { value: ALL_CARS, label: t('notifications.scopeAll') },
  ...vehicleLabels(vehicleStore.vehicles).map((car) => ({
    value: String(car.id),
    label: car.label,
  })),
])
const carFilter = computed((): number | null =>
  vehicleStore.hasMultipleVehicles &&
  vehicleStore.vehicles.some((car) => String(car.id) === carChoice.value)
    ? Number(carChoice.value)
    : null,
)
// A car that has left the account leaves the list on all cars, not on nothing.
const shownCar = computed({
  get: () => (carFilter.value === null ? ALL_CARS : String(carFilter.value)),
  set: (choice) => (carChoice.value = choice),
})
const carNotifications = computed(() =>
  props.notifications.filter((n) => shownForCar(n, carFilter.value)),
)

const hasUnarchived = computed(() => carNotifications.value.some((n) => !n.isArchived))
const canChange = computed(
  () => !props.loading && carNotifications.value.length > 0 && connection.reachable,
)

const filteredNotifications = computed(() =>
  carNotifications.value.filter((n) => n.isArchived === (activeTab.value === 'archived')),
)

const {
  displayItems: pagedNotifications,
  sentinelRef,
  reset,
  observe,
  disconnect,
} = useInfiniteScroll(filteredNotifications, PAGE_SIZE)

// The list scrolls in the dialog's body, so the sentinel is watched from there.
function observeList() {
  const sentinel = sentinelRef.value
  if (sentinel) observe(scrollParent(sentinel))
  else disconnect()
}

// The sentinel comes and goes with the list (while loading, on an empty tab), so each new one is
// watched as it appears.
watch(sentinelRef, observeList)

watch(
  () => props.notifications.length,
  () => reset(),
)

watch(
  () => props.open,
  (open) => {
    if (!open) return
    activeTab.value = 'active'
    carChoice.value = ALL_CARS
    reset()
  },
)

// A tab or car starts on its first page.
watch([activeTab, carFilter], async () => {
  reset()
  await nextTick()
  observeList()
})
</script>

<template>
  <DetailModal :open="open" :title="t('notifications.title')" @close="emit('close')">
    <template #navigation>
      <SettingsTabs
        v-model="activeTab"
        :tabs="tabs"
        :label="t('notifications.listsLabel')"
        :id-prefix="id"
      />
    </template>

    <div v-if="actionError" class="notif-panel__error text-danger" role="alert">
      <font-awesome-icon icon="triangle-exclamation" />
      {{ errorMessage(actionError) }}
    </div>

    <div v-if="fetchError && !loading" class="notif-panel__error text-danger" role="alert">
      <font-awesome-icon icon="triangle-exclamation" />
      <span>{{ errorMessage(fetchError) }}</span>
      <button class="btn btn-sm btn-outline-secondary" @click="emit('retry')">
        {{ t('common.retry') }}
      </button>
    </div>

    <select
      v-if="vehicleStore.hasMultipleVehicles"
      v-model="shownCar"
      class="form-select notif-panel__cars"
      :aria-label="t('notifications.scope')"
    >
      <option v-for="option in carOptions" :key="option.value" :value="option.value">
        {{ option.label }}
      </option>
    </select>

    <!-- One panel, holding the chosen tab's list. -->
    <div
      :id="`${id}-panel-${activeTab}`"
      role="tabpanel"
      :aria-labelledby="`${id}-tab-${activeTab}`"
      tabindex="0"
    >
      <div v-if="loading" class="notif-panel__empty text-muted">
        <font-awesome-icon icon="spinner" spin />
        {{ t('common.loading') }}
      </div>

      <div
        v-else-if="filteredNotifications.length === 0 && !fetchError"
        class="notif-panel__empty text-muted"
      >
        <font-awesome-icon icon="bell-slash" class="notif-panel__empty-icon" />
        <span>{{
          activeTab === 'archived' ? t('notifications.emptyArchived') : t('notifications.empty')
        }}</span>
      </div>

      <template v-else-if="filteredNotifications.length > 0">
        <ul class="detail-list">
          <li v-for="n in pagedNotifications" :key="n.id" class="detail-list__item notif-item">
            <font-awesome-icon
              :icon="categoryIcon(n.category)"
              class="detail-list__item-icon notif-item__icon"
              aria-hidden="true"
            />
            <div class="notif-item__content">
              <span v-if="vehicleStore.carLabelFor(n.vehicleId)" class="notif-item__car">
                <font-awesome-icon icon="car" aria-hidden="true" />
                {{ vehicleStore.carLabelFor(n.vehicleId) }}
              </span>
              <span class="notif-item__title">{{ n.title }}</span>
              <span class="notif-item__body">{{ n.body }}</span>
              <span class="notif-item__time text-muted">{{ relativeTime(n.createdAt) }}</span>
            </div>
            <div v-if="connection.reachable" class="notif-item__actions">
              <button
                v-if="!n.isArchived"
                class="notif-item__btn"
                :title="t('notifications.archive')"
                :aria-label="t('notifications.archive')"
                @click="emit('archive', n.id)"
              >
                <font-awesome-icon icon="box-archive" aria-hidden="true" />
              </button>
              <button
                class="notif-item__btn notif-item__btn--danger"
                :title="t('notifications.delete')"
                :aria-label="t('notifications.delete')"
                @click="emit('delete', n.id)"
              >
                <font-awesome-icon icon="trash" aria-hidden="true" />
              </button>
            </div>
          </li>
        </ul>
        <div ref="sentinelRef" aria-hidden="true" />
      </template>
    </div>

    <!-- Archiving or deleting them all (of the chosen car) asks first, with a second tap. Keyed by
         the car, so a first tap made for another car is forgotten, never carried over. -->
    <template #footer>
      <template v-if="canChange">
        <ConfirmButton
          v-if="activeTab === 'active' && hasUnarchived"
          :key="`archive-${carFilter}`"
          class="btn-outline-secondary"
          icon="box-archive"
          :label="t('notifications.archiveAll')"
          :confirm-label="t('notifications.confirmArchiveAll')"
          @confirm="emit('archiveAll', carFilter)"
        />
        <ConfirmButton
          :key="`delete-${carFilter}`"
          class="btn-outline-secondary"
          icon="trash"
          :label="t('notifications.deleteAll')"
          :confirm-label="t('notifications.confirmDeleteAll')"
          :confirm-hint="t('notifications.deleteAllHint')"
          @confirm="emit('deleteAll', carFilter)"
        />
      </template>
    </template>
  </DetailModal>
</template>
