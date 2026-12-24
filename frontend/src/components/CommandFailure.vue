<script setup lang="ts">
import { useI18n } from 'vue-i18n'
import { commandReasonText } from '@/utils/commandReason'

// Why a command did not go through. With a detail, the car refused it and the detail is the
// gateway's own reason: translated where it is a known one, else in its words (English whatever the
// interface language), so it follows the translated message rather than replacing it. Its own words
// stay in the title, to look up or report. Without one, the request never reached the car.
defineProps<{ detail: string | null }>()

const { t } = useI18n()
</script>

<template>
  <span class="command-failure text-danger" role="alert">
    {{ detail ? t('control.rejected') : t('control.error') }}
    <span v-if="detail" class="command-failure__detail" :title="detail">{{
      commandReasonText(detail, t)
    }}</span>
  </span>
</template>
