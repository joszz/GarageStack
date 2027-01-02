<script setup lang="ts">
import { nextTick, onMounted, ref, shallowRef } from 'vue'
import { useI18n } from 'vue-i18n'
import { useUpdateNotice } from '@/composables/useUpdateNotice'
import { APP_VERSION } from '@/utils/appVersion'
import { SITE_URL } from '@/utils/projectLinks'
import { isUnseenVersion, markVersionSeen } from '@/utils/seenVersion'
import type WhatsNewModalComponent from './WhatsNewModal.vue'

const { t } = useI18n()
const { version: newerVersion, refresh } = useUpdateNotice()
onMounted(refresh)

const thisYear = new Date().getFullYear()

// Updated since this browser last looked: a dot, until the dialog has been opened.
const unseen = ref(isUnseenVersion(APP_VERSION))

// Loaded on first use, and mounted closed first: its transition only plays for a change of `open`.
const whatsNew = shallowRef<typeof WhatsNewModalComponent | null>(null)
const open = ref(false)

async function openWhatsNew() {
  if (!whatsNew.value) {
    whatsNew.value = (await import('./WhatsNewModal.vue')).default
    await nextTick()
  }
  open.value = true
  unseen.value = false
  markVersionSeen(APP_VERSION)
}
</script>

<template>
  <!-- The bottom of the menu: the running version, and a newer release when there is one. Both open
       what changed. -->
  <div class="app-meta">
    <a class="app-meta__copyright" :href="SITE_URL" target="_blank" rel="noopener"
      >© {{ thisYear }} GarageStack</a
    >
    <button type="button" class="app-meta__version" @click="openWhatsNew">
      <template v-if="APP_VERSION">
        {{ APP_VERSION }}<span class="visually-hidden">: {{ t('updates.title') }}</span>
      </template>
      <template v-else>{{ t('updates.title') }}</template>
      <span v-if="unseen" class="app-meta__dot" :title="t('updates.justUpdated')">
        <span class="visually-hidden">{{ t('updates.justUpdated') }}</span>
      </span>
    </button>
    <button
      v-if="newerVersion"
      type="button"
      class="app-meta__update"
      :aria-label="t('updates.availableLabel', { version: newerVersion })"
      :title="t('updates.availableLabel', { version: newerVersion })"
      @click="openWhatsNew"
    >
      <font-awesome-icon icon="circle-up" aria-hidden="true" />
      <span>{{ t('updates.available', { version: newerVersion }) }}</span>
    </button>
    <component :is="whatsNew" v-if="whatsNew" :open="open" @close="open = false" />
  </div>
</template>
