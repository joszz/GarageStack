<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import ConfirmButton from '@/components/ConfirmButton.vue'
import DetailModal from '@/components/DetailModal.vue'
import { useStoreAction } from '@/composables/useStoreAction'
import type { Reminder } from '@/services/reminderApi'
import { useRemindersStore } from '@/stores/reminders'

// A reminder: what, when, a note, and whether it comes back. One that is there is ticked off or
// deleted from here too.

const props = defineProps<{
  open: boolean
  vin: string
  /** The one to change; null makes a new one. */
  reminder: Reminder | null
}>()

const emit = defineEmits<{ close: [] }>()

const { t } = useI18n()
const store = useRemindersStore()

const name = ref('')
const dueOn = ref('')
const notes = ref('')
// v-model.number leaves an emptied field as '', which is no repeat.
const repeatMonths = ref<number | ''>('')
const validationError = ref<string | null>(null)
const { busy, error: actionError, run } = useStoreAction(() => store.actionError)
const formError = computed(() => validationError.value ?? actionError.value)

watch(
  () => props.open,
  (isOpen) => {
    if (!isOpen) return
    validationError.value = null
    actionError.value = null
    name.value = props.reminder?.name ?? ''
    dueOn.value = props.reminder?.dueOn ?? ''
    notes.value = props.reminder?.notes ?? ''
    repeatMonths.value = props.reminder?.repeatMonths ?? ''
  },
  { immediate: true },
)

function close() {
  if (!busy.value) emit('close')
}

async function closeAfter(action: () => Promise<unknown>) {
  validationError.value = null
  if (await run(action)) emit('close')
}

async function submit() {
  if (!name.value.trim() || !dueOn.value) {
    validationError.value = t(
      name.value.trim() ? 'reminders.form.dateRequired' : 'reminders.form.nameRequired',
    )
    return
  }
  await closeAfter(() =>
    store.save(props.vin, props.reminder?.id ?? null, {
      name: name.value.trim(),
      dueOn: dueOn.value,
      notes: notes.value.trim() || null,
      repeatMonths: repeatMonths.value === '' ? null : repeatMonths.value,
    }),
  )
}

async function complete(reminder: Reminder) {
  await closeAfter(() => store.complete(props.vin, reminder.id))
}

async function remove(reminder: Reminder) {
  await closeAfter(() => store.remove(props.vin, reminder.id))
}
</script>

<template>
  <DetailModal
    :open="open"
    :title="reminder ? t('reminders.edit') : t('reminders.add')"
    @close="close"
  >
    <form id="reminder-form" class="form-stack" novalidate @submit.prevent="submit">
      <div class="form-group">
        <label for="reminder-name">{{ t('reminders.form.name') }}</label>
        <input
          id="reminder-name"
          v-model="name"
          type="text"
          class="form-control"
          :placeholder="t('reminders.form.namePlaceholder')"
          maxlength="200"
        />
      </div>
      <div class="form-row">
        <div class="form-group">
          <label for="reminder-date">{{ t('reminders.form.date') }}</label>
          <input id="reminder-date" v-model="dueOn" type="date" class="form-control" />
        </div>
        <div class="form-group">
          <label for="reminder-repeat">{{ t('reminders.form.repeat') }}</label>
          <input
            id="reminder-repeat"
            v-model.number="repeatMonths"
            type="number"
            min="1"
            max="120"
            class="form-control"
          />
        </div>
      </div>
      <p class="text-muted text-xs">{{ t('reminders.form.hint') }}</p>
      <div class="form-group">
        <label for="reminder-notes">{{ t('reminders.form.notes') }}</label>
        <textarea
          id="reminder-notes"
          v-model="notes"
          class="form-control"
          rows="2"
          maxlength="1000"
        />
      </div>
      <p v-if="formError" class="text-danger text-sm" role="alert">{{ formError }}</p>
    </form>

    <template #footer>
      <template v-if="reminder">
        <ConfirmButton
          class="btn-outline-secondary me-auto"
          :disabled="busy"
          icon="trash"
          :label="t('reminders.delete')"
          :confirm-label="t('reminders.confirmDelete')"
          @confirm="remove(reminder)"
        />
        <button
          type="button"
          class="btn btn-outline-secondary"
          :disabled="busy"
          @click="complete(reminder)"
        >
          <font-awesome-icon icon="check" />{{ t('reminders.done') }}
        </button>
      </template>
      <button
        v-else
        type="button"
        class="btn btn-outline-secondary"
        :disabled="busy"
        @click="close"
      >
        {{ t('common.cancel') }}
      </button>
      <button type="submit" form="reminder-form" class="btn btn-primary" :disabled="busy">
        {{ t('reminders.form.save') }}
      </button>
    </template>
  </DetailModal>
</template>
