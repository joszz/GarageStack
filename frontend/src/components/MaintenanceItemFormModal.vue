<script setup lang="ts">
import { ref, watch, computed } from 'vue'
import { useI18n } from 'vue-i18n'
import DetailModal from './DetailModal.vue'
import MaintenanceSuggestions from './MaintenanceSuggestions.vue'
import { useMaintenanceStore } from '@/stores/maintenance'
import type { MaintenanceItem } from '@/services/maintenanceApi'
import { useUnits } from '@/composables/useUnits'
import { useStoreAction } from '@/composables/useStoreAction'
import { useMeasureField } from '@/composables/useMeasureField'

const props = defineProps<{
  open: boolean
  vin: string
  item: MaintenanceItem | null
  /** The name a new item starts with, from a suggestion chosen in the planner. */
  suggestedName?: string
}>()

const emit = defineEmits<{ (e: 'close'): void }>()

const { t } = useI18n()
const store = useMaintenanceStore()
const units = useUnits()

const name = ref('')
const notes = ref('')
const interval = useMeasureField(units, 'distance')
// v-model.number leaves an emptied field as '', which is no interval in months.
const intervalMonths = ref<number | ''>('')
const lastServiceDate = ref('')
const lastServiceOdometer = useMeasureField(units, 'distance')
const validationError = ref<string | null>(null)
const distanceUnit = computed(() => ({ unit: units.value.symbol('distance') }))
const { busy: saving, error: actionError, run } = useStoreAction(() => store.actionError)
const formError = computed(() => validationError.value ?? actionError.value)

const isEdit = computed(() => props.item !== null)
const title = computed(() => (isEdit.value ? t('maintenance.editItem') : t('maintenance.addItem')))

watch(
  () => props.open,
  (isOpen) => {
    if (!isOpen) return
    validationError.value = null
    actionError.value = null
    const item = props.item
    name.value = item?.name ?? props.suggestedName ?? ''
    notes.value = item?.notes ?? ''
    interval.load(item?.intervalKm ?? null)
    intervalMonths.value = item?.intervalMonths ?? ''
    lastServiceDate.value = ''
    lastServiceOdometer.load(null)
  },
)

function close() {
  if (saving.value) return
  emit('close')
}

async function submit() {
  validationError.value = null
  if (!name.value.trim()) {
    validationError.value = t('maintenance.form.validationNameRequired')
    return
  }
  const intervalKm = interval.metric()
  const months = intervalMonths.value === '' ? null : intervalMonths.value
  if (intervalKm == null && months == null) {
    validationError.value = t('maintenance.form.validationIntervalRequired')
    return
  }

  const item = props.item
  const fields = {
    name: name.value.trim(),
    notes: notes.value.trim() || null,
    intervalKm,
    intervalMonths: months,
  }
  const saved = await run(() =>
    item
      ? store.updateItem(props.vin, item.id, fields)
      : store.createItem(props.vin, {
          ...fields,
          lastServiceDate: lastServiceDate.value || null,
          lastServiceOdometerKm: lastServiceOdometer.metric(),
        }),
  )
  if (saved) emit('close')
}
</script>

<template>
  <DetailModal :open="open" :title="title" @close="close">
    <form id="maintenance-form" class="form-stack" novalidate @submit.prevent="submit">
      <div class="form-group">
        <label for="maintenance-name">{{ t('maintenance.form.name') }}</label>
        <input
          id="maintenance-name"
          v-model="name"
          type="text"
          class="form-control"
          :placeholder="t('maintenance.form.namePlaceholder')"
          maxlength="200"
        />
        <MaintenanceSuggestions v-if="!isEdit" @pick="name = $event" />
      </div>

      <div class="form-group">
        <label for="maintenance-notes">{{ t('maintenance.form.notes') }}</label>
        <textarea
          id="maintenance-notes"
          v-model="notes"
          class="form-control"
          rows="2"
          maxlength="1000"
        />
      </div>

      <div class="form-row">
        <div class="form-group">
          <label for="maintenance-interval-km">{{
            t('maintenance.form.intervalDistance', distanceUnit)
          }}</label>
          <input
            id="maintenance-interval-km"
            v-model.number="interval.shown"
            type="number"
            min="1"
            max="1000000"
            class="form-control"
          />
        </div>
        <div class="form-group">
          <label for="maintenance-interval-months">{{
            t('maintenance.form.intervalMonths')
          }}</label>
          <input
            id="maintenance-interval-months"
            v-model.number="intervalMonths"
            type="number"
            min="1"
            max="120"
            class="form-control"
          />
        </div>
      </div>
      <p class="text-muted text-xs">{{ t('maintenance.form.intervalHint') }}</p>

      <template v-if="!isEdit">
        <div class="form-row">
          <div class="form-group">
            <label for="maintenance-last-date">{{ t('maintenance.form.lastServiceDate') }}</label>
            <input
              id="maintenance-last-date"
              v-model="lastServiceDate"
              type="date"
              class="form-control"
            />
          </div>
          <div class="form-group">
            <label for="maintenance-last-odo">{{
              t('maintenance.form.lastServiceOdometer', distanceUnit)
            }}</label>
            <input
              id="maintenance-last-odo"
              v-model.number="lastServiceOdometer.shown"
              type="number"
              min="0"
              class="form-control"
            />
          </div>
        </div>
        <p class="text-muted text-xs">{{ t('maintenance.form.lastServiceHint') }}</p>
      </template>

      <p v-if="formError" class="text-danger text-sm" role="alert">{{ formError }}</p>
    </form>

    <template #footer>
      <button type="button" class="btn btn-outline-secondary" :disabled="saving" @click="close">
        {{ t('common.cancel') }}
      </button>
      <button type="submit" form="maintenance-form" class="btn btn-primary" :disabled="saving">
        {{ t('maintenance.form.save') }}
      </button>
    </template>
  </DetailModal>
</template>
