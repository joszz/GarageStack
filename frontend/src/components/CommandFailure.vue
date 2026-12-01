<script setup lang="ts">
import { useI18n } from 'vue-i18n'

// Why a command did not go through. With a detail, the car refused it and the detail is the
// gateway's own reason, in its words (English whatever the interface language), so it follows the
// translated message rather than replacing it. Without one, the request never reached the car.
defineProps<{ detail: string | null }>()

const { t } = useI18n()
</script>

<template>
  <span class="command-failure text-danger" role="alert">
    {{ detail ? t('control.rejected') : t('control.error') }}
    <span v-if="detail" class="command-failure__detail">{{ detail }}</span>
  </span>
</template>
