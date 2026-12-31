<script setup lang="ts">
import '@/assets/webhooks.css'
import { onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { webhooksApi, type Webhook, type WebhookInput } from '@/services/webhooksApi'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { formatDateTime } from '@/utils/format'
import { WEBHOOKS_GUIDE_URL } from '@/utils/projectLinks'
import ConfirmButton from '../ConfirmButton.vue'
import SettingsToggle from '../SettingsToggle.vue'
import CopyField from './CopyField.vue'
import WebhookForm from './WebhookForm.vue'

// The addresses every notification is sent to, one list for everyone who uses this GarageStack.
const { t } = useI18n()
const errorMessage = useErrorMessage()

const webhooks = ref<Webhook[]>([])
const adding = ref(false)
/** The one being changed, and the one a test is under way to. */
const editing = ref<number | null>(null)
const testing = ref<number | null>(null)
const secret = ref<string | null>(null)
const error = ref<string | null>(null)
const busy = ref(false)

/** Runs one request at a time, and says what went wrong. Answers whether it worked. */
async function run(action: () => Promise<void>): Promise<boolean> {
  if (busy.value) return false
  error.value = null
  busy.value = true
  try {
    await action()
    return true
  } catch (e) {
    error.value = errorMessage(e)
    return false
  } finally {
    busy.value = false
  }
}

onMounted(() => run(async () => void (webhooks.value = await webhooksApi.list())))

const replace = (changed: Webhook) =>
  (webhooks.value = webhooks.value.map((other) => (other.id === changed.id ? changed : other)))

const add = (input: WebhookInput) =>
  run(async () => {
    const created = await webhooksApi.add(input)
    webhooks.value = [...webhooks.value, created.webhook]
    secret.value = created.secret
    adding.value = false
  })

const change = (id: number, input: WebhookInput) =>
  run(async () => {
    replace(await webhooksApi.change(id, input))
    editing.value = null
  })

const remove = (id: number) =>
  run(async () => {
    await webhooksApi.remove(id)
    webhooks.value = webhooks.value.filter((webhook) => webhook.id !== id)
  })

async function test(id: number) {
  testing.value = id
  await run(async () => void replace(await webhooksApi.test(id)))
  testing.value = null
}

function startAdding() {
  editing.value = null
  secret.value = null
  adding.value = true
}

function startEditing(id: number) {
  adding.value = false
  editing.value = id
}

/** Where it goes, without the rest of the address: that is often a key. */
const hostOf = ({ url }: Webhook) => (URL.canParse(url) ? new URL(url).host : url)

const typesOf = ({ categories }: Webhook) =>
  categories.length > 0
    ? t('webhooks.typeCount', { n: categories.length }, categories.length)
    : t('webhooks.allTypes')

function lastDelivery({ lastDelivery: last }: Webhook): string {
  if (!last) return t('webhooks.neverSent')
  const date = formatDateTime(last.at)
  if (last.delivered) return t('webhooks.delivered', { date })
  return last.statusCode === null
    ? t('webhooks.unreachable', { date })
    : t('webhooks.refused', { date, code: last.statusCode })
}
</script>

<template>
  <SettingsToggle
    class="settings-toggle--stacked"
    :label="t('webhooks.title')"
    :desc="t('webhooks.desc')"
  >
    <template #control>
      <div v-if="secret" class="form-stack" role="status">
        <p class="text-sm">{{ t('webhooks.secretOnce') }}</p>
        <CopyField :value="secret" :label="t('webhooks.secret')" />
      </div>

      <p v-if="error" class="text-danger text-sm" role="alert">{{ error }}</p>

      <div v-if="webhooks.length" class="detail-list">
        <div v-for="webhook in webhooks" :key="webhook.id" class="detail-list__item webhook-item">
          <WebhookForm
            v-if="editing === webhook.id"
            :webhook="webhook"
            :busy="busy"
            :submit-label="t('webhooks.save')"
            @submit="change(webhook.id, $event)"
            @cancel="editing = null"
          />
          <template v-else>
            <font-awesome-icon icon="tower-broadcast" class="detail-list__item-icon" />
            <div class="webhook-item__text">
              <span class="detail-list__item-label">{{ webhook.name }}</span>
              <span class="settings-toggle__desc"
                >{{ hostOf(webhook) }} · {{ typesOf(webhook) }}</span
              >
              <!-- Read out after a test: this line is where its answer appears. -->
              <span
                class="settings-toggle__desc"
                :class="{ 'text-danger': webhook.lastDelivery?.delivered === false }"
                aria-live="polite"
                >{{ lastDelivery(webhook) }}</span
              >
            </div>
            <div class="webhook-item__actions">
              <button
                type="button"
                class="btn btn-sm btn-outline-secondary"
                :disabled="busy"
                :aria-label="t('webhooks.testNamed', { name: webhook.name })"
                @click="test(webhook.id)"
              >
                {{ testing === webhook.id ? t('webhooks.testing') : t('webhooks.test') }}
              </button>
              <button
                type="button"
                class="btn btn-sm btn-outline-secondary"
                :aria-label="t('webhooks.editNamed', { name: webhook.name })"
                @click="startEditing(webhook.id)"
              >
                {{ t('webhooks.edit') }}
              </button>
              <ConfirmButton
                class="btn-sm btn-outline-secondary"
                :label="t('webhooks.delete')"
                :aria-label="t('webhooks.deleteNamed', { name: webhook.name })"
                :confirm-label="t('webhooks.confirmDelete')"
                :confirm-aria-label="t('webhooks.confirmDeleteNamed', { name: webhook.name })"
                @confirm="remove(webhook.id)"
              />
            </div>
          </template>
        </div>
      </div>

      <WebhookForm
        v-if="adding"
        :busy="busy"
        :submit-label="t('webhooks.add')"
        @submit="add"
        @cancel="adding = false"
      />
      <div v-else class="webhook-item__actions">
        <button type="button" class="btn btn-outline-secondary" @click="startAdding">
          <font-awesome-icon icon="plus" aria-hidden="true" />
          {{ t('webhooks.add') }}
        </button>
        <a :href="WEBHOOKS_GUIDE_URL" class="text-sm" target="_blank" rel="noopener">{{
          t('webhooks.guide')
        }}</a>
      </div>
    </template>
  </SettingsToggle>
</template>
