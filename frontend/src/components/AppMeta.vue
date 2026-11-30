<script setup lang="ts">
import { useI18n } from 'vue-i18n'
import { useUpdateNotice } from '@/composables/useUpdateNotice'
import { APP_VERSION } from '@/utils/appVersion'
import { REPOSITORY_URL } from '@/utils/projectLinks'

const { t } = useI18n()
const { notice: updateNotice } = useUpdateNotice()

// Joined in script rather than the template, which drops a whitespace-only text node before the version
const copyrightLabel = ['© 2026 GarageStack', APP_VERSION].filter(Boolean).join(' ')
</script>

<template>
  <!-- The bottom of the menu: the running version, and a link to a newer release when there is one. -->
  <div class="app-meta">
    <a class="app-meta__copyright" :href="REPOSITORY_URL" target="_blank" rel="noopener">{{
      copyrightLabel
    }}</a>
    <a
      v-if="updateNotice"
      class="app-meta__update"
      :href="updateNotice.releaseUrl"
      target="_blank"
      rel="noopener noreferrer"
      :aria-label="t('updates.availableLabel', { version: updateNotice.version })"
      :title="t('updates.availableLabel', { version: updateNotice.version })"
    >
      <font-awesome-icon icon="circle-up" aria-hidden="true" />
      <span>{{ t('updates.available', { version: updateNotice.version }) }}</span>
    </a>
  </div>
</template>
