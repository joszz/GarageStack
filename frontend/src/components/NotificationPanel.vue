<script setup lang="ts">
import '@/assets/notifications.css'
import { ref, computed, watch, nextTick, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import DetailModal from './DetailModal.vue'
import SettingsTabs from './SettingsTabs.vue'
import ConfirmFooter from './ConfirmFooter.vue'
import ChipGroup from './ChipGroup.vue'
import type { AppNotification } from '@/services/notificationsApi'
import { useInfiniteScroll } from '@/composables/useInfiniteScroll'
import { useRelativeTime } from '@/composables/useRelativeTime'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { useConnection } from '@/composables/useConnection'
import { useVehicleStore } from '@/stores/vehicle'
import { scrollParent } from '@/utils/viewport'
import { vehicleLabels } from '@/utils/vehicleLabels'
import { shownForCar } from '@/utils/notificationCategories'
import type { ChipOption } from '@/utils/chips'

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
  'engine-start': ['fas', 'car'],
  'unlocked-parked': ['fas', 'lock-open'],
  'doors-open-parked': ['fas', 'door-open'],
  'windows-open-parked': ['fas', 'wind'],
  'moved-parked': ['fas', 'truck-pickup'],
  'vehicle-message': ['fas', 'message'],
  'climate-schedule': ['fas', 'calendar-days'],
  'climate-run': ['fas', 'clock'],
  'low-12v': ['fas', 'car-battery'],
  'low-fuel': ['fas', 'gas-pump'],
  'gateway-login': ['fas', 'triangle-exclamation'],
  'data-stale': ['fas', 'clock'],
  'place-arrival': ['fas', 'house'],
  'place-departure': ['fas', 'arrow-right-from-bracket'],
  'weekly-summary': ['fas', 'chart-line'],
  'monthly-summary': ['fas', 'chart-line'],
}

function categoryIcon(category: string | null): string[] {
  if (category?.startsWith('maintenance-')) return ['fas', 'screwdriver-wrench']
  if (category?.startsWith('rdw-')) return ['fas', 'clipboard-check']
  return (category && CATEGORY_ICONS[category]) || ['fas', 'bell']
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
type BulkAction = 'archiveAll' | 'deleteAll'

// The settings dialog's row of tabs, one list each.
const tabs = computed(() => [
  { id: 'active' as const, icon: 'bell', label: t('notifications.active') },
  { id: 'archived' as const, icon: 'box-archive', label: t('notifications.archived') },
])
const activeTab = ref<NotificationTab>('active')
const pendingAction = ref<BulkAction | null>(null)

const BULK_QUESTIONS: Record<BulkAction, string> = {
  archiveAll: 'notifications.confirmArchiveAll',
  deleteAll: 'notifications.confirmDeleteAll',
}

// With two or more cars the list can show one car: its notifications and those about no car,
// such as the MG sign-in failing. With one car there is nothing to choose, and none is in force
// whatever was chosen before, so a one-car account always sees every notification.
const ALL_CARS = 'all'
const carChoice = ref<string>(ALL_CARS)
const carOptions = computed((): ChipOption<string>[] => [
  { value: ALL_CARS, label: t('notifications.scopeAll') },
  ...vehicleLabels(vehicleStore.vehicles).map((car) => ({
    value: String(car.id),
    label: car.label,
    icon: 'car',
  })),
])
const carFilter = computed((): number | null =>
  vehicleStore.hasMultipleVehicles &&
  vehicleStore.vehicles.some((car) => String(car.id) === carChoice.value)
    ? Number(carChoice.value)
    : null,
)
const carNotifications = computed(() =>
  props.notifications.filter((n) => shownForCar(n, carFilter.value)),
)

const hasUnarchived = computed(() => carNotifications.value.some((n) => !n.isArchived))
const canChange = computed(
  () => !props.loading && carNotifications.value.length > 0 && connection.reachable,
)

function confirmBulkAction() {
  if (pendingAction.value === 'archiveAll') emit('archiveAll', carFilter.value)
  else if (pendingAction.value === 'deleteAll') emit('deleteAll', carFilter.value)
  pendingAction.value = null
}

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
    pendingAction.value = null
    reset()
  },
)

// A tab or car starts on its first page, and a question asked for another list no longer stands.
watch([activeTab, carFilter], async () => {
  pendingAction.value = null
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

    <ChipGroup
      v-if="vehicleStore.hasMultipleVehicles"
      v-model="carChoice"
      class="notif-panel__cars"
      :options="carOptions"
      :group-label="t('notifications.scope')"
    />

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

    <!-- Archiving or deleting them all asks first, in the footer, as every dialog does. -->
    <template #footer>
      <ConfirmFooter
        v-if="pendingAction"
        :question="t(BULK_QUESTIONS[pendingAction])"
        @cancel="pendingAction = null"
        @confirm="confirmBulkAction"
      />
      <template v-else-if="canChange">
        <button
          v-if="activeTab === 'active' && hasUnarchived"
          class="btn btn-outline-secondary"
          @click="pendingAction = 'archiveAll'"
        >
          <font-awesome-icon icon="box-archive" />{{ t('notifications.archiveAll') }}
        </button>
        <button class="btn btn-outline-secondary" @click="pendingAction = 'deleteAll'">
          <font-awesome-icon icon="trash" />{{ t('notifications.deleteAll') }}
        </button>
      </template>
    </template>
  </DetailModal>
</template>
