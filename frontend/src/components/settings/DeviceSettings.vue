<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { useMediaQuery } from '@/composables/useMediaQuery'
import { useKeepScreenOnOffered } from '@/composables/useScreenWakeLock'
import { usePhoneGpsOffered, usePhoneGpsStatus } from '@/composables/usePhoneGpsRecorder'
import { hapticsSupported } from '@/utils/haptics'
import SettingsToggle from '../SettingsToggle.vue'
import HapticSetting from './HapticSetting.vue'
import SettingsSection from './SettingsSection.vue'

const { t } = useI18n()
const settings = useUiSettingsStore()
const screenOffered = useKeepScreenOnOffered()
const gpsOffered = usePhoneGpsOffered()
const { denied, recording } = usePhoneGpsStatus()
// A browser on a computer says it can vibrate too, so the touch screen tells them apart.
const touchScreen = useMediaQuery('(pointer: coarse)')
const hapticsOffered = computed(() => touchScreen.value && hapticsSupported())
</script>

<template>
  <!-- What stays with this device. The screen and the GPS only in the installed app: a browser tab
       dims like any other page, and only an app kept on screen can follow the phone's GPS. -->
  <SettingsSection v-if="screenOffered || hapticsOffered" :title="t('settings.device.title')">
    <div class="settings-toggles">
      <HapticSetting v-if="hapticsOffered" />
      <SettingsToggle
        v-if="screenOffered"
        v-model="settings.keepScreenOn"
        :label="t('settings.keepScreenOn.label')"
        :desc="t('settings.keepScreenOn.desc')"
        input-id="footer-toggle-keep-screen-on"
      />
      <SettingsToggle
        v-if="screenOffered && gpsOffered"
        v-model="settings.recordPhoneGps"
        :label="t('settings.phoneGps.label')"
        :desc="t('settings.phoneGps.desc')"
        :disabled="!settings.keepScreenOn"
        input-id="footer-toggle-record-phone-gps"
      >
        <template #note>
          <p v-if="!settings.keepScreenOn" class="text-muted text-sm">
            {{ t('settings.phoneGps.needsScreen') }}
          </p>
          <p v-else-if="denied" class="text-danger text-sm" role="alert">
            {{ t('settings.phoneGps.denied') }}
          </p>
          <p v-else-if="recording" class="text-muted text-sm" role="status">
            {{ t('settings.phoneGps.recording') }}
          </p>
        </template>
      </SettingsToggle>
    </div>
  </SettingsSection>
</template>
