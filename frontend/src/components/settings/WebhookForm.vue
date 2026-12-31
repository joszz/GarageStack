<script setup lang="ts">
import { computed, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import ChipGroup from '@/components/ChipGroup.vue'
import {
  WEBHOOK_NAME_MAX_LENGTH,
  WEBHOOK_URL_MAX_LENGTH,
  type WebhookInput,
} from '@/services/webhooksApi'
import { NOTIFICATION_CATEGORY_IDS, notificationLabelKey } from '@/utils/notificationCategories'

// The fields of a webhook, for a new one and to change one.
const props = defineProps<{
  webhook?: WebhookInput
  busy: boolean
  submitLabel: string
}>()
const emit = defineEmits<{ submit: [input: WebhookInput]; cancel: [] }>()

const { t } = useI18n()
const id = useId()

const name = ref(props.webhook?.name ?? '')
const url = ref(props.webhook?.url ?? '')
const categories = ref<string[]>([...(props.webhook?.categories ?? [])])
const which = ref<'all' | 'some'>(categories.value.length > 0 ? 'some' : 'all')

const whichOptions = computed(() => [
  { value: 'all' as const, label: t('webhooks.allTypes') },
  { value: 'some' as const, label: t('webhooks.someTypes') },
])
// Every type there is, whatever this car can raise: the webhook is for all cars there will be.
const typeOptions = computed(() =>
  NOTIFICATION_CATEGORY_IDS.map((category) => ({
    value: category as string,
    label: t(notificationLabelKey(category)),
  })),
)

// "Only these" with none chosen would mean every type to the server.
const complete = computed(
  () =>
    !!name.value.trim() &&
    !!url.value.trim() &&
    (which.value === 'all' || categories.value.length > 0),
)

function submit() {
  if (!complete.value || props.busy) return
  emit('submit', {
    name: name.value.trim(),
    url: url.value.trim(),
    categories: which.value === 'all' ? [] : categories.value,
  })
}
</script>

<template>
  <form class="form-stack webhook-form" @submit.prevent="submit">
    <div>
      <label class="form-label" :for="`${id}-name`">{{ t('webhooks.name') }}</label>
      <input
        :id="`${id}-name`"
        v-model="name"
        class="form-control"
        :maxlength="WEBHOOK_NAME_MAX_LENGTH"
        :placeholder="t('webhooks.namePlaceholder')"
      />
    </div>
    <div>
      <label class="form-label" :for="`${id}-url`">{{ t('webhooks.url') }}</label>
      <input
        :id="`${id}-url`"
        v-model="url"
        class="form-control"
        type="url"
        inputmode="url"
        autocomplete="off"
        :maxlength="WEBHOOK_URL_MAX_LENGTH"
        placeholder="http://homeassistant.local:8123/api/webhook/..."
      />
    </div>
    <ChipGroup
      v-model="which"
      class="toggle-chip-group--segmented"
      :options="whichOptions"
      :group-label="t('webhooks.which')"
    />
    <ChipGroup
      v-if="which === 'some'"
      v-model="categories"
      :options="typeOptions"
      :group-label="t('webhooks.someTypes')"
    />
    <div class="webhook-form__actions">
      <button type="submit" class="btn btn-primary" :disabled="busy || !complete">
        {{ submitLabel }}
      </button>
      <button type="button" class="btn btn-outline-secondary" @click="emit('cancel')">
        {{ t('common.cancel') }}
      </button>
    </div>
  </form>
</template>
