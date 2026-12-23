<script setup lang="ts">
import { ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import DetailModal from './DetailModal.vue'
import { useVehicleStore } from '@/stores/vehicle'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { formatTime } from '@/utils/format'
import {
  LIVE_TRIP_MAX_HOURS,
  liveTripApi,
  liveTripUrl,
  type LiveTripLink,
} from '@/services/liveTripApi'

/**
 * Live trip links of the car shown: a link that shows the drive under way, or the next one, on a
 * map to whoever it is sent to, and ends with the drive. Made here, sent from here, stopped here.
 */
const props = defineProps<{ open: boolean }>()
const emit = defineEmits<{ close: [] }>()

/** The hours a link can stay open, should the drive not end first. */
const HOUR_CHOICES = [1, 2, 4, 8, LIVE_TRIP_MAX_HOURS] as const

const { t } = useI18n()
const vehicleStore = useVehicleStore()
const errorMessage = useErrorMessage()

const links = ref<LiveTripLink[]>([])
const hours = ref<number>(2)
const made = ref<string | null>(null)
const busy = ref(false)
const error = ref<string | null>(null)
const copyResult = ref<'idle' | 'copied' | 'failed'>('idle')
const shareFailed = ref(false)
// The share sheet is a phone's (and some desktops'); where the browser has none, copying stays.
const canShare = typeof navigator.share === 'function'

async function load() {
  const vin = vehicleStore.activeVin
  if (!vin) return
  try {
    links.value = await liveTripApi.list(vin)
  } catch (e) {
    error.value = errorMessage(e)
  }
}

watch(
  () => props.open,
  (open) => {
    made.value = null
    error.value = null
    copyResult.value = 'idle'
    shareFailed.value = false
    if (open) void load()
  },
  { immediate: true },
)

async function make() {
  const vin = vehicleStore.activeVin
  if (!vin) return
  busy.value = true
  error.value = null
  copyResult.value = 'idle'
  try {
    const created = await liveTripApi.create(vin, hours.value)
    made.value = liveTripUrl(created.token)
    links.value = [created.link, ...links.value]
  } catch (e) {
    error.value = errorMessage(e)
  } finally {
    busy.value = false
  }
}

async function stop(link: LiveTripLink) {
  const vin = vehicleStore.activeVin
  if (!vin) return
  error.value = null
  try {
    await liveTripApi.stop(vin, link.id)
    links.value = links.value.filter((l) => l.id !== link.id)
  } catch (e) {
    error.value = errorMessage(e)
  }
}

async function copy() {
  if (!made.value) return
  try {
    if (!navigator.clipboard?.writeText) throw new Error('no clipboard')
    await navigator.clipboard.writeText(made.value)
    copyResult.value = 'copied'
  } catch {
    copyResult.value = 'failed'
  }
}

async function share() {
  if (!made.value) return
  shareFailed.value = false
  try {
    await navigator.share({
      title: t('liveTrip.title'),
      text: t('liveTrip.shareText'),
      url: made.value,
    })
  } catch (e) {
    // Closing the share sheet without picking anyone rejects too; that is no failure.
    if (!(e instanceof DOMException && e.name === 'AbortError')) shareFailed.value = true
  }
}
</script>

<template>
  <DetailModal :open="open" :title="t('liveTrip.manage')" @close="emit('close')">
    <div class="live-links">
      <p class="live-links__note">{{ t('liveTrip.intro') }}</p>

      <div class="form-group">
        <label for="live-links-hours">{{ t('liveTrip.hours') }}</label>
        <select id="live-links-hours" v-model.number="hours" class="form-select">
          <option v-for="h in HOUR_CHOICES" :key="h" :value="h">
            {{ t('liveTrip.hoursOption', h) }}
          </option>
        </select>
      </div>
      <button
        type="button"
        class="btn btn-primary"
        :disabled="busy || !vehicleStore.activeVin"
        @click="make"
      >
        <font-awesome-icon icon="tower-broadcast" aria-hidden="true" />
        {{ t('liveTrip.make') }}
      </button>

      <template v-if="made">
        <input
          class="form-control live-links__url"
          :value="made"
          :aria-label="t('liveTrip.address')"
          readonly
          @focus="($event.target as HTMLInputElement).select()"
        />
        <div class="live-links__send">
          <button v-if="canShare" type="button" class="btn btn-outline-secondary" @click="share">
            <font-awesome-icon icon="share-nodes" aria-hidden="true" />
            {{ t('liveTrip.share') }}
          </button>
          <button type="button" class="btn btn-outline-secondary" @click="copy">
            <font-awesome-icon
              :icon="copyResult === 'copied' ? 'check' : 'copy'"
              aria-hidden="true"
            />
            {{ t('liveTrip.copy') }}
          </button>
        </div>
        <p v-if="copyResult === 'copied'" class="live-links__note" role="status">
          {{ t('liveTrip.copied') }}
        </p>
        <p v-else-if="copyResult === 'failed'" class="live-links__note" role="alert">
          {{ t('liveTrip.copyFailed') }}
        </p>
        <p v-if="shareFailed" class="live-links__note" role="alert">
          {{ t('liveTrip.shareFailed') }}
        </p>
        <p class="live-links__note">{{ t('liveTrip.onlyOnce') }}</p>
      </template>

      <p v-if="error" class="error-state" role="alert">{{ error }}</p>

      <template v-if="links.length">
        <h3 class="card-title live-links__heading">{{ t('liveTrip.open') }}</h3>
        <ul class="live-links__list">
          <li v-for="link in links" :key="link.id" class="live-links__row">
            <span>
              {{
                link.state === 'driving' ? t('liveTrip.stateDriving') : t('liveTrip.stateWaiting')
              }}
              <span class="text-muted">
                {{ t('liveTrip.until', { time: formatTime(link.expiresAt) }) }}
              </span>
            </span>
            <button type="button" class="btn btn-sm btn-outline-secondary" @click="stop(link)">
              {{ t('liveTrip.stop') }}
            </button>
          </li>
        </ul>
      </template>
    </div>
  </DetailModal>
</template>
