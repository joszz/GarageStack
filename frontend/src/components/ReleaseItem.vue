<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import ReleaseNoteList from './ReleaseNoteList.vue'
import ReleaseText from './ReleaseText.vue'
import StatusBadge from './StatusBadge.vue'
import type { Release } from '@/services/updatesApi'
import { formatDate } from '@/utils/format'

// One release in the What's new dialog, folded to its name until it is opened.
const props = defineProps<{ release: Release; open?: boolean }>()

const { t } = useI18n()

// The upgrade notes of a release still to come are gathered at the top of the dialog instead.
const sections = computed(() =>
  props.release.age === 'newer'
    ? props.release.sections.filter((section) => section.kind !== 'upgrade')
    : props.release.sections,
)
const emptyText = computed(() => {
  if (sections.value.length || props.release.intro.length) return null
  return props.release.sections.length ? t('updates.onlyUpgradeNotes') : t('updates.nothingToTell')
})
</script>

<template>
  <details class="release-item" :open="open">
    <summary class="release-item__summary">
      <font-awesome-icon icon="chevron-right" class="release-item__chevron" aria-hidden="true" />
      <span class="release-item__name">
        <span class="release-item__version">v{{ release.version }}</span>
        <span v-if="release.title" lang="en">{{ release.title }}</span>
        <StatusBadge v-if="release.age === 'installed'" variant="secondary">{{
          t('updates.installed')
        }}</StatusBadge>
      </span>
      <time class="release-item__date" :datetime="release.publishedAt">{{
        formatDate(release.publishedAt)
      }}</time>
    </summary>
    <div class="release-item__body">
      <p v-for="(paragraph, index) in release.intro" :key="index" lang="en">
        <ReleaseText :text="paragraph" />
      </p>
      <section v-for="(section, index) in sections" :key="index">
        <h4 v-if="section.kind === 'other'" class="detail-modal__section-title" lang="en">
          {{ section.heading }}
        </h4>
        <h4 v-else class="detail-modal__section-title">
          {{ t(`updates.sections.${section.kind}`) }}
        </h4>
        <ReleaseNoteList :notes="section.notes" />
      </section>
      <p v-if="emptyText" class="text-muted">{{ emptyText }}</p>
      <a class="release-link" :href="release.url" target="_blank" rel="noopener noreferrer">{{
        t('updates.fullNotes')
      }}</a>
    </div>
  </details>
</template>
