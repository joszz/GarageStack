<script setup lang="ts">
import { ref, computed, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import DetailModal from './DetailModal.vue'
import ConfirmButton from './ConfirmButton.vue'
import { useMaintenanceStore } from '@/stores/maintenance'
import { useVehicleStore } from '@/stores/vehicle'
import type { MaintenanceItem } from '@/services/maintenanceApi'
import { dueStatusVariant, formatIntervalSummary } from '@/utils/maintenance'
import { localDateKey, localDay } from '@/utils/dates'
import { formatDate } from '@/utils/format'
import { ODOMETER_FORMAT } from '@/utils/units'
import { useUnits } from '@/composables/useUnits'
import { useMeasureField } from '@/composables/useMeasureField'
import { useStoreAction } from '@/composables/useStoreAction'
import StatusBadge from '@/components/StatusBadge.vue'
import { useConnection } from '@/composables/useConnection'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { currencySymbol, formatCurrency } from '@/utils/currency'

const props = defineProps<{
  open: boolean
  vin: string
  item: MaintenanceItem | null
}>()

const emit = defineEmits<{ (e: 'close'): void; (e: 'edit', item: MaintenanceItem): void }>()

const { t } = useI18n()
// Logging, editing and deleting need the server: without it the item and its history are only read.
const connection = useConnection()
const store = useMaintenanceStore()
const vehicleStore = useVehicleStore()
const units = useUnits()

const performedAt = ref('')
const odometer = useMeasureField(units, 'distance')
const logNotes = ref('')
// v-model.number leaves an emptied field as '', which sends no cost.
const logCost = ref<number | ''>('')
const settings = useUiSettingsStore()
const currency = computed(() => settings.effectiveCurrency)
// Logging a service, removing a log entry and deleting the item each show their own outcome.
const failure = () => store.actionError
const { busy: logSaving, error: logError, run: runLog } = useStoreAction(failure)
const { error: historyError, run: runHistory } = useStoreAction(failure)
const { busy: deleting, error: deleteError, run: runDelete } = useStoreAction(failure)

const currentItem = computed(() => store.items.find((i) => i.id === props.item?.id) ?? props.item)
const logEntries = computed(() => (props.item ? (store.logEntries[props.item.id] ?? []) : []))

watch(
  () => props.open,
  (isOpen) => {
    if (!isOpen || !props.item) return
    deleteError.value = null
    logError.value = null
    historyError.value = null
    performedAt.value = localDateKey(new Date())
    odometer.load(vehicleStore.currentStatus?.odometerKm ?? null)
    logNotes.value = ''
    logCost.value = ''
    store.fetchLog(props.vin, props.item.id)
  },
)

async function submitLog() {
  const item = props.item
  if (!item) return
  const logged = await runLog(() =>
    store.logService(props.vin, item.id, {
      performedAt: performedAt.value,
      odometerKm: odometer.metric(),
      notes: logNotes.value.trim() || null,
      cost: logCost.value === '' ? null : logCost.value,
    }),
  )
  if (logged) {
    logNotes.value = ''
    logCost.value = ''
  }
}

async function removeLogEntry(logId: number) {
  const item = props.item
  if (!item) return
  await runHistory(() => store.deleteLogEntry(props.vin, item.id, logId))
}

// The modal only closes once the item is really gone; a refused delete stays on screen.
async function deleteItem() {
  const item = props.item
  if (!item) return
  deleteError.value = null
  const deleted = await runDelete(() => store.deleteItem(props.vin, item.id))
  if (deleted) emit('close')
}
</script>

<template>
  <DetailModal
    :open="open && item !== null"
    :title="currentItem?.name ?? ''"
    wide
    @close="emit('close')"
  >
    <div v-if="currentItem">
      <section class="detail-modal__section maintenance-detail">
        <div class="maintenance-detail__summary">
          <StatusBadge :variant="dueStatusVariant(currentItem.dueStatus)">
            {{ t(`maintenance.status.${currentItem.dueStatus}`) }}
          </StatusBadge>
          <span class="text-muted text-sm">{{ formatIntervalSummary(currentItem, t, units) }}</span>
        </div>

        <p v-if="currentItem.nextDueOdometerKm != null" class="text-sm">
          {{ t('maintenance.nextDueOdometer') }}:
          {{ units.format('distance', currentItem.nextDueOdometerKm, ODOMETER_FORMAT) }}
        </p>
        <p v-if="currentItem.nextDueDate" class="text-sm">
          {{ t('maintenance.nextDueDate') }}: {{ formatDate(localDay(currentItem.nextDueDate)) }}
        </p>
        <p v-if="currentItem.notes" class="text-muted text-sm">{{ currentItem.notes }}</p>
      </section>

      <section v-if="connection.reachable" class="detail-modal__section">
        <h3 class="detail-modal__section-title">{{ t('maintenance.logService') }}</h3>
        <form class="form-stack maintenance-log-form" @submit.prevent="submitLog">
          <div class="form-row">
            <div class="form-group">
              <label for="log-performed-at">{{ t('maintenance.logForm.performedAt') }}</label>
              <input id="log-performed-at" v-model="performedAt" type="date" class="form-control" />
            </div>
            <div class="form-group">
              <label for="log-odometer">{{
                t('maintenance.logForm.odometer', { unit: units.symbol('distance') })
              }}</label>
              <input
                id="log-odometer"
                v-model.number="odometer.shown"
                type="number"
                min="0"
                class="form-control"
              />
            </div>
          </div>
          <div class="form-group">
            <label for="log-cost">{{
              t('maintenance.logForm.cost', { currency: currencySymbol(currency) })
            }}</label>
            <input
              id="log-cost"
              v-model.number="logCost"
              type="number"
              min="0"
              step="0.01"
              inputmode="decimal"
              class="form-control"
            />
          </div>
          <div class="form-group">
            <label for="log-notes">{{ t('maintenance.logForm.notes') }}</label>
            <input
              id="log-notes"
              v-model="logNotes"
              type="text"
              class="form-control"
              maxlength="1000"
            />
          </div>
          <p v-if="logError" class="text-danger text-sm" role="alert">{{ logError }}</p>
          <button type="submit" class="btn btn-primary btn-sm" :disabled="logSaving">
            {{ t('maintenance.logForm.submit') }}
          </button>
        </form>
      </section>

      <section class="detail-modal__section">
        <h3 class="detail-modal__section-title">{{ t('maintenance.history') }}</h3>
        <p v-if="historyError" class="text-danger text-sm" role="alert">{{ historyError }}</p>
        <p v-if="logEntries.length === 0" class="text-muted text-sm">
          {{ t('maintenance.noHistory') }}
        </p>
        <ul v-else class="maintenance-history">
          <li v-for="entry in logEntries" :key="entry.id" class="maintenance-history__row">
            <span>{{ formatDate(localDay(entry.performedAt)) }}</span>
            <span v-if="entry.odometerKm != null" class="text-muted">
              {{ units.format('distance', entry.odometerKm, ODOMETER_FORMAT) }}
            </span>
            <span v-if="entry.cost != null">{{ formatCurrency(entry.cost, currency) }}</span>
            <span v-if="entry.notes" class="text-muted">{{ entry.notes }}</span>
            <!-- An entry moves the item's last service back, and there is no undo. -->
            <ConfirmButton
              v-if="connection.reachable"
              class="btn-sm btn-outline-secondary maintenance-history__delete"
              icon="trash"
              :aria-label="t('maintenance.deleteLogEntry')"
              :confirm-label="t('maintenance.confirmDelete')"
              :confirm-aria-label="t('maintenance.confirmDeleteLogEntryLabel')"
              @confirm="removeLogEntry(entry.id)"
            />
          </li>
        </ul>
      </section>
    </div>

    <template #footer>
      <template v-if="connection.reachable">
        <span v-if="deleteError" class="text-danger text-sm" role="alert">{{ deleteError }}</span>
        <ConfirmButton
          class="btn-outline-secondary me-auto"
          :disabled="deleting"
          icon="trash"
          :label="t('maintenance.delete')"
          :confirm-label="t('maintenance.confirmDelete')"
          :confirm-hint="t('maintenance.deleteHint')"
          @confirm="deleteItem"
        />
        <button v-if="currentItem" class="btn btn-primary" @click="emit('edit', currentItem)">
          <font-awesome-icon icon="pen-to-square" />{{ t('maintenance.editItem') }}
        </button>
      </template>
    </template>
  </DetailModal>
</template>
