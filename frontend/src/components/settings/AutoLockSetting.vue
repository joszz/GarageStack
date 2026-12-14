<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useUnits } from '@/composables/useUnits'
import { useErrorMessage } from '@/composables/useErrorMessage'
import {
  AUTO_LOCK_LIMITS,
  autoLockApi,
  type AutoLock,
  type AutoLockSettings,
} from '@/services/autoLockApi'
import { formatDateTime } from '@/utils/format'
import SettingsToggle from '../SettingsToggle.vue'
import RangeControl from '../RangeControl.vue'

// Walk-away locking: the Worker locks the car when it was left unlocked. Kept on the server, which
// the Worker reads, so the switch saves at once; the finer settings save with their button.
const props = defineProps<{ vin: string }>()

const { t } = useI18n()
const errorMessage = useErrorMessage()
const units = useUnits()

const saved = ref<AutoLock | null>(null)
const draft = ref<AutoLockSettings | null>(null)
const busy = ref(false)
const error = ref<string | null>(null)
const done = ref(false)

function settingsOf(rule: AutoLock): AutoLockSettings {
  const { enabled, delayMinutes, usePhone, phoneDistanceMeters } = rule
  return { enabled, delayMinutes, usePhone, phoneDistanceMeters }
}

function reset() {
  draft.value = saved.value ? settingsOf(saved.value) : null
}

watch(
  () => props.vin,
  async (vin) => {
    error.value = null
    saved.value = null
    reset()
    try {
      const rule = await autoLockApi.get(vin)
      if (vin !== props.vin) return
      saved.value = rule
      reset()
    } catch (e) {
      error.value = errorMessage(e)
    }
  },
  { immediate: true },
)

async function save(settings: AutoLockSettings) {
  if (busy.value) return
  error.value = null
  done.value = false
  busy.value = true
  try {
    saved.value = await autoLockApi.save(props.vin, settings)
    reset()
    done.value = true
  } catch (e) {
    error.value = errorMessage(e)
    reset()
  } finally {
    busy.value = false
  }
}

// The value being saved, shown until the save ends: then the switch shows what the server holds,
// which flips it back by itself when saving failed.
const savingEnabled = ref<boolean | null>(null)

const enabled = computed({
  get: () => savingEnabled.value ?? draft.value?.enabled ?? false,
  set: (value: boolean) => void toggle(value),
})

async function toggle(value: boolean) {
  if (!saved.value || busy.value) return
  savingEnabled.value = value
  await save({ ...settingsOf(saved.value), enabled: value })
  savingEnabled.value = null
}

const changed = computed(() => {
  const now = draft.value
  const before = saved.value
  if (!now || !before) return false
  return (
    now.delayMinutes !== before.delayMinutes ||
    now.usePhone !== before.usePhone ||
    now.phoneDistanceMeters !== before.phoneDistanceMeters
  )
})

function submit() {
  if (draft.value && changed.value) void save(draft.value)
}

const delayText = computed(() =>
  draft.value?.delayMinutes
    ? t('settings.autoLock.delayMinutes', draft.value.delayMinutes)
    : t('settings.autoLock.noDelay'),
)

const distanceText = computed(() =>
  draft.value
    ? (units.value.format('distance', draft.value.phoneDistanceMeters / 1000, { decimals: 2 }) ??
      '')
    : '',
)

// What the last lock did, and when: "Locked on 9 Oct 2026, 18:12, when the polls ...".
const lastRun = computed(() => {
  const rule = saved.value
  if (!rule?.lastRunAt || !rule.lastOutcome) return null
  const time = formatDateTime(rule.lastRunAt)
  const how = rule.lastTrigger ? t(`settings.autoLock.trigger.${rule.lastTrigger}`) : ''
  return t(`settings.autoLock.lastRun.${rule.lastOutcome}`, { time, how })
})
</script>

<template>
  <SettingsToggle
    v-model="enabled"
    input-id="settings-auto-lock"
    icon="lock"
    :label="t('settings.autoLock.label')"
    :desc="t('settings.autoLock.desc')"
    :disabled="busy || !saved"
  >
    <template #note>
      <p v-if="lastRun" class="text-muted text-sm" data-test="auto-lock-last-run">
        {{ lastRun }}
      </p>
      <p v-if="error" class="text-danger text-sm" role="alert">{{ error }}</p>
    </template>
  </SettingsToggle>
  <SettingsToggle
    v-if="draft && saved?.enabled"
    class="settings-toggle--stacked"
    :label="t('settings.autoLock.whenLabel')"
    :desc="t('settings.autoLock.whenDesc')"
  >
    <template #control>
      <form class="auto-lock-form" novalidate @submit.prevent="submit">
        <RangeControl
          v-model="draft.delayMinutes"
          icon="clock"
          :label="t('settings.autoLock.delay')"
          :value-text="delayText"
          :min="AUTO_LOCK_LIMITS.delayMinutes.min"
          :max="AUTO_LOCK_LIMITS.delayMinutes.max"
          :step="AUTO_LOCK_LIMITS.delayMinutes.step"
          :disabled="busy"
        />
        <p class="text-xs text-muted">{{ t('settings.autoLock.delayHint') }}</p>
        <SettingsToggle
          v-model="draft.usePhone"
          input-id="settings-auto-lock-phone"
          :label="t('settings.autoLock.usePhone')"
          :desc="t('settings.autoLock.usePhoneDesc')"
          :disabled="busy"
        />
        <RangeControl
          v-if="draft.usePhone"
          v-model="draft.phoneDistanceMeters"
          icon="mobile-screen"
          :label="t('settings.autoLock.phoneDistance')"
          :value-text="distanceText"
          :min="AUTO_LOCK_LIMITS.phoneDistanceMeters.min"
          :max="AUTO_LOCK_LIMITS.phoneDistanceMeters.max"
          :step="AUTO_LOCK_LIMITS.phoneDistanceMeters.step"
          :disabled="busy"
        />
        <div class="auto-lock-form__actions">
          <button type="submit" class="btn btn-primary" :disabled="busy || !changed">
            {{ t('settings.autoLock.save') }}
          </button>
          <button
            type="button"
            class="btn btn-outline-secondary"
            :disabled="busy || !changed"
            @click="reset"
          >
            {{ t('settings.autoLock.undo') }}
          </button>
        </div>
      </form>
    </template>
    <template #note>
      <p v-if="done && !changed" class="text-muted text-sm" role="status">
        {{ t('settings.autoLock.saved') }}
      </p>
    </template>
  </SettingsToggle>
</template>
