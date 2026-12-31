<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import {
  API_TOKEN_NAME_MAX_LENGTH,
  apiTokensApi,
  type ApiToken,
  type ApiTokenScope,
} from '@/services/apiTokensApi'
import { apiUrl } from '@/services/apiCore'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { formatDateTime } from '@/utils/format'
import { MCP_URL } from '@/utils/projectLinks'
import SettingsToggle from '../SettingsToggle.vue'
import ChipGroup from '../ChipGroup.vue'
import ConfirmButton from '../ConfirmButton.vue'
import CopyField from './CopyField.vue'

// Tokens for scripts, dashboards and gadgets. They read; where the deployment allows it, one can be
// made to send commands as well, for a limited time. A new token is shown once, to be copied; the
// list only ever shows how each one starts.
const { t } = useI18n()
const errorMessage = useErrorMessage()

const tokens = ref<ApiToken[]>([])
// Off until the API says the page is served: a deployment switches it on (API_REFERENCE_ENABLED).
const referenceEnabled = ref(false)
// Off as well until the API says otherwise (API_TOKEN_COMMANDS_ENABLED).
const commandsEnabled = ref(false)
const name = ref('')
const scope = ref<ApiTokenScope>('read')
const LIFETIMES = [30, 90, 365]
const expiresInDays = ref(90)
const created = ref<string | null>(null)
const error = ref<string | null>(null)
const busy = ref(false)
// What an assistant's MCP client is given, with a token, to answer questions about the car.
const mcpAddress = new URL(apiUrl('/api/mcp'), window.location.href).href
onMounted(async () => {
  void apiTokensApi
    .options()
    .then((options) => {
      referenceEnabled.value = options.referenceEnabled
      commandsEnabled.value = options.commandsEnabled
    })
    .catch(() => {})
  try {
    tokens.value = await apiTokensApi.list()
  } catch (e) {
    error.value = errorMessage(e)
  }
})

const scopeOptions = computed(() => [
  { value: 'read' as const, label: t('settings.apiTokens.scopeRead') },
  { value: 'commands' as const, label: t('settings.apiTokens.scopeCommands') },
])
const lifetimeOptions = computed(() =>
  LIFETIMES.map((days) => ({ value: days, label: t('settings.apiTokens.days', { n: days }) })),
)

async function create() {
  const trimmed = name.value.trim()
  if (!trimmed || busy.value) return
  error.value = null
  busy.value = true
  try {
    const result = await apiTokensApi.create(
      scope.value === 'commands'
        ? { name: trimmed, scope: 'commands', expiresInDays: expiresInDays.value }
        : { name: trimmed, scope: 'read' },
    )
    created.value = result.token
    name.value = ''
    scope.value = 'read'
    tokens.value = [result.details, ...tokens.value]
  } catch (e) {
    error.value = errorMessage(e)
  } finally {
    busy.value = false
  }
}

// The first tap asks, the second revokes: a script using the token stops working at once.
async function revoke(id: number) {
  error.value = null
  try {
    await apiTokensApi.revoke(id)
    tokens.value = tokens.value.filter((token) => token.id !== id)
  } catch (e) {
    error.value = errorMessage(e)
  }
}

const isExpired = (token: ApiToken) =>
  token.expiresAt !== null && Date.parse(token.expiresAt) <= Date.now()

// Only for a token that differs from the plain one: it sends commands, or it ends.
function limits(token: ApiToken): string {
  const parts: string[] = []
  if (token.scope === 'commands') parts.push(t('settings.apiTokens.sendsCommands'))
  if (token.expiresAt) {
    const date = formatDateTime(token.expiresAt)
    parts.push(t(`settings.apiTokens.${isExpired(token) ? 'expired' : 'expires'}`, { date }))
  }
  return parts.join(' · ')
}

function usage(token: ApiToken): string {
  const createdText = t('settings.apiTokens.createdAt', { date: formatDateTime(token.createdAt) })
  const usedText = token.lastUsedAt
    ? t('settings.apiTokens.lastUsed', { date: formatDateTime(token.lastUsedAt) })
    : t('settings.apiTokens.neverUsed')
  return `${createdText} · ${usedText}`
}
</script>

<template>
  <!-- Stacked: the form and the token list need the row's whole width. -->
  <SettingsToggle
    class="settings-toggle--stacked"
    :label="t('settings.apiTokens.title')"
    :desc="t('settings.apiTokens.desc')"
  >
    <template #control>
      <form class="form-stack" @submit.prevent="create">
        <template v-if="commandsEnabled">
          <ChipGroup
            v-model="scope"
            class="toggle-chip-group--segmented"
            :options="scopeOptions"
            :group-label="t('settings.apiTokens.scope')"
          />
          <template v-if="scope === 'commands'">
            <p class="settings-toggle__desc">{{ t('settings.apiTokens.commandsDesc') }}</p>
            <ChipGroup
              v-model="expiresInDays"
              class="toggle-chip-group--segmented"
              :options="lifetimeOptions"
              :group-label="t('settings.apiTokens.lifetime')"
            />
          </template>
        </template>
        <div class="api-token-form">
          <input
            v-model="name"
            class="form-control"
            :maxlength="API_TOKEN_NAME_MAX_LENGTH"
            :placeholder="t('settings.apiTokens.namePlaceholder')"
            :aria-label="t('settings.apiTokens.nameLabel')"
          />
          <button type="submit" class="btn btn-primary" :disabled="busy || !name.trim()">
            {{ t('settings.apiTokens.create') }}
          </button>
        </div>
      </form>

      <div v-if="created" class="form-stack" role="status">
        <p class="text-sm">{{ t('settings.apiTokens.copyNow') }}</p>
        <CopyField :value="created" :label="t('settings.apiTokens.newToken')" />
      </div>

      <p v-if="error" class="text-danger text-sm" role="alert">{{ error }}</p>

      <div v-if="tokens.length" class="detail-list">
        <div v-for="token in tokens" :key="token.id" class="detail-list__item api-token-item">
          <font-awesome-icon icon="key" class="detail-list__item-icon" />
          <div class="api-token-row">
            <span class="detail-list__item-label">{{ token.name }}</span>
            <span class="settings-toggle__desc">{{ token.prefix }}… · {{ usage(token) }}</span>
            <span
              v-if="limits(token)"
              class="settings-toggle__desc"
              :class="{ 'text-danger': isExpired(token) }"
              >{{ limits(token) }}</span
            >
          </div>
          <ConfirmButton
            class="btn-sm btn-outline-secondary api-token-revoke"
            :label="t('settings.apiTokens.revoke')"
            :aria-label="t('settings.apiTokens.revokeNamed', { name: token.name })"
            :confirm-label="t('settings.apiTokens.confirmRevoke')"
            :confirm-aria-label="t('settings.apiTokens.confirmRevokeNamed', { name: token.name })"
            @confirm="revoke(token.id)"
          />
        </div>
      </div>
      <p v-else class="settings-toggle__desc">{{ t('settings.apiTokens.none') }}</p>

      <!-- An AI assistant reads the car through a token too, over the Model Context Protocol. -->
      <div class="form-stack">
        <p class="settings-toggle__desc">
          {{ t('settings.apiTokens.mcpDesc') }}
          <a :href="MCP_URL" target="_blank" rel="noopener">{{
            t('settings.apiTokens.mcpHelp')
          }}</a>
        </p>
        <CopyField :value="mcpAddress" :label="t('settings.apiTokens.mcpAddress')" />
      </div>

      <!-- The API's own page: every endpoint, and a way to try each one with this session. -->
      <a
        v-if="referenceEnabled"
        class="btn btn-outline-secondary btn-sm api-token-reference"
        :href="apiUrl('/api/reference/')"
        target="_blank"
        rel="noopener"
      >
        <font-awesome-icon icon="book" />
        {{ t('settings.apiTokens.reference') }}
      </a>
    </template>
  </SettingsToggle>
</template>
