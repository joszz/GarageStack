<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { calendarApi, calendarFeedUrl, webcalUrl, type CalendarLink } from '@/services/calendarApi'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { formatDateTime } from '@/utils/format'
import SettingsToggle from '../SettingsToggle.vue'
import ConfirmButton from '../ConfirmButton.vue'
import CopyField from './CopyField.vue'

// A calendar app subscribes to the APK, maintenance due dates and climate schedules. The link's
// token opens that feed and nothing else, and is shown once, to be copied; after that only whether
// there is one, so it can be replaced or stopped.
const { t, locale } = useI18n()
const errorMessage = useErrorMessage()

const link = ref<CalendarLink | null>(null)
const feedUrl = ref<string | null>(null)
const error = ref<string | null>(null)
const busy = ref(false)
// Replacing or stopping the link breaks every calendar subscribed to it: the first tap asks.
onMounted(async () => {
  try {
    link.value = await calendarApi.status()
  } catch (e) {
    error.value = errorMessage(e)
  }
})

const usage = computed(() => {
  const current = link.value
  if (!current?.exists || !current.createdAt) return ''
  const made = t('settings.calendarFeed.createdAt', { date: formatDateTime(current.createdAt) })
  const used = current.lastUsedAt
    ? t('settings.calendarFeed.lastUsed', { date: formatDateTime(current.lastUsedAt) })
    : t('settings.calendarFeed.neverUsed')
  return `${made} · ${used}`
})

async function create() {
  if (busy.value) return
  error.value = null
  busy.value = true
  try {
    const result = await calendarApi.create()
    link.value = result.details
    feedUrl.value = calendarFeedUrl(result.token, locale.value)
  } catch (e) {
    error.value = errorMessage(e)
  } finally {
    busy.value = false
  }
}

async function stop() {
  if (busy.value) return
  error.value = null
  busy.value = true
  try {
    await calendarApi.stop()
    link.value = { exists: false, createdAt: null, lastUsedAt: null }
    feedUrl.value = null
  } catch (e) {
    error.value = errorMessage(e)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <!-- Stacked: the link and its buttons need the row's whole width. -->
  <SettingsToggle
    class="settings-toggle--stacked"
    :label="t('settings.calendarFeed.title')"
    :desc="t('settings.calendarFeed.desc')"
  >
    <template #control>
      <div v-if="feedUrl" class="form-stack" role="status">
        <p class="text-sm">{{ t('settings.calendarFeed.copyNow') }}</p>
        <CopyField :value="feedUrl" :label="t('settings.calendarFeed.link')" />
        <a class="btn btn-primary calendar-feed__subscribe" :href="webcalUrl(feedUrl)">
          <font-awesome-icon icon="calendar-days" />
          {{ t('settings.calendarFeed.subscribe') }}
        </a>
      </div>

      <p v-else-if="link?.exists" class="settings-toggle__desc">
        {{ t('settings.calendarFeed.active') }} · {{ usage }}
      </p>

      <p v-if="error" class="text-danger text-sm" role="alert">{{ error }}</p>

      <div v-if="link" class="calendar-feed__actions">
        <ConfirmButton
          :class="link.exists ? 'btn-outline-secondary' : 'btn-primary'"
          :disabled="busy"
          :icon="link.exists ? 'rotate' : 'link'"
          :label="
            link.exists ? t('settings.calendarFeed.replace') : t('settings.calendarFeed.create')
          "
          :confirm-label="link.exists ? t('settings.calendarFeed.confirmReplace') : undefined"
          :confirm-hint="t('settings.calendarFeed.replaceHint')"
          @confirm="create"
        />
        <ConfirmButton
          v-if="link.exists"
          class="btn-outline-secondary"
          :disabled="busy"
          :label="t('settings.calendarFeed.stop')"
          :confirm-label="t('settings.calendarFeed.confirmStop')"
          @confirm="stop"
        />
      </div>
    </template>
  </SettingsToggle>
</template>
