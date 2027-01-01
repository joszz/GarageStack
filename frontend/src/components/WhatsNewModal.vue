<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import '@/assets/whatsNew.css'
import DetailModal from './DetailModal.vue'
import ReleaseItem from './ReleaseItem.vue'
import ReleaseNoteList from './ReleaseNoteList.vue'
import StatusBadge from './StatusBadge.vue'
import { useAsyncRequest } from '@/composables/useAsyncRequest'
import { useRelativeTime } from '@/composables/useRelativeTime'
import { useUpdateNotice } from '@/composables/useUpdateNotice'
import { updatesApi, type UpdateOverview } from '@/services/updatesApi'
import { KOFI_URL, RELEASES_URL, SPONSORS_URL, UPDATING_URL } from '@/utils/projectLinks'

// What the version at the bottom of the menu opens: the version that runs beside the newest one,
// what to know before updating, and what changed in every release in between, not only the newest.
const props = defineProps<{ open: boolean }>()
const emit = defineEmits<{ close: [] }>()

const { t, locale } = useI18n()
const { relativeTime } = useRelativeTime()
const { apply: applyNotice } = useUpdateNotice()
const { loading, error, run } = useAsyncRequest()

const overview = ref<UpdateOverview | null>(null)
const checking = ref(false)

function show(answer: UpdateOverview) {
  overview.value = answer
  // The menu may have asked days ago, in an app that stays open.
  applyNotice(answer.status === 'available' ? answer.latestVersion : null)
}

const load = () => run(updatesApi.releases, show)

watch(
  () => props.open,
  (open) => {
    // Closed and opened again during a check: its answer is on its way, and is the newer one.
    if (open && !checking.value) void load()
  },
  { immediate: true },
)

async function checkNow() {
  checking.value = true
  await run(updatesApi.check, show)
  checking.value = false
}

const releases = computed(() => overview.value?.releases ?? [])
const newer = computed(() => releases.value.filter((release) => release.age === 'newer'))
const others = computed(() => releases.value.filter((release) => release.age !== 'newer'))

const upgradeNotes = computed(() =>
  newer.value.flatMap((release) => {
    const notes = release.sections
      .filter((section) => section.kind === 'upgrade')
      .flatMap((section) => section.notes)
    return notes.length ? [{ version: release.version, notes }] : []
  }),
)

// Someone far behind has dozens: the newest in view, the rest a click away, so they do not bury
// the list of releases.
const UPGRADE_NOTES_SHOWN = 3
const shownUpgradeNotes = computed(() => upgradeNotes.value.slice(0, UPGRADE_NOTES_SHOWN))
const foldedUpgradeNotes = computed(() => upgradeNotes.value.slice(UPGRADE_NOTES_SHOWN))

const available = computed(() => overview.value?.status === 'available')
const canCheck = computed(
  () =>
    !!overview.value && overview.value.status !== 'off' && overview.value.status !== 'unversioned',
)

// Why there is no list of releases, when there is none.
const explanation = computed(() => {
  switch (overview.value?.status) {
    case 'off':
      return t('updates.off')
    case 'unversioned':
      return t('updates.unversioned')
    case 'unknown':
      return overview.value.checkFailed ? null : t('updates.unknown')
    default:
      return null
  }
})

// Said beside a failure as well: it is how old the list is.
const lastChecked = computed(() =>
  overview.value?.checkedAt
    ? t('updates.lastChecked', { when: relativeTime(overview.value.checkedAt) })
    : null,
)
const failure = computed(
  () => error.value ?? (overview.value?.checkFailed ? t('updates.checkFailed') : null),
)
</script>

<template>
  <DetailModal :title="t('updates.title')" :open="open" wide @close="emit('close')">
    <div v-if="overview" class="whats-new__versions">
      <dl v-if="overview.installedVersion" class="whats-new__version">
        <dt>{{ t('updates.installed') }}</dt>
        <dd>v{{ overview.installedVersion }}</dd>
      </dl>
      <template v-if="available">
        <font-awesome-icon icon="arrow-right" class="whats-new__arrow" aria-hidden="true" />
        <dl class="whats-new__version whats-new__version--latest">
          <dt>{{ t('updates.latest') }}</dt>
          <dd>v{{ overview.latestVersion }}</dd>
        </dl>
        <StatusBadge variant="info">{{ t('updates.newerCount', newer.length) }}</StatusBadge>
      </template>
      <StatusBadge v-else-if="overview.status === 'upToDate'" variant="success">{{
        t('updates.upToDate')
      }}</StatusBadge>
    </div>
    <div v-else-if="loading" class="skeleton skeleton--text skeleton--text-lg" />

    <p v-if="explanation" class="detail-modal__hint">{{ explanation }}</p>

    <div class="whats-new__check">
      <div role="status">
        <p v-if="lastChecked" class="text-muted">{{ lastChecked }}</p>
        <p v-if="failure" class="text-danger">{{ failure }}</p>
      </div>
      <button
        v-if="!overview && error"
        type="button"
        class="btn btn-outline-secondary btn-sm"
        @click="load"
      >
        {{ t('common.retry') }}
      </button>
      <button
        v-if="canCheck"
        type="button"
        class="btn btn-outline-secondary btn-sm"
        :disabled="checking"
        @click="checkNow"
      >
        <font-awesome-icon icon="rotate" :spin="checking" aria-hidden="true" />
        {{ t('updates.checkNow') }}
      </button>
    </div>

    <section v-if="upgradeNotes.length" class="whats-new__upgrade">
      <h3 class="whats-new__upgrade-title">
        <font-awesome-icon icon="triangle-exclamation" aria-hidden="true" />
        {{ t('updates.beforeUpdating') }}
      </h3>
      <template v-for="{ version, notes } in shownUpgradeNotes" :key="version">
        <h4 class="whats-new__upgrade-version">v{{ version }}</h4>
        <ReleaseNoteList :notes="notes" />
      </template>
      <details v-if="foldedUpgradeNotes.length" class="whats-new__upgrade-more">
        <summary>{{ t('updates.moreUpgradeNotes', foldedUpgradeNotes.length) }}</summary>
        <template v-for="{ version, notes } in foldedUpgradeNotes" :key="version">
          <h4 class="whats-new__upgrade-version">v{{ version }}</h4>
          <ReleaseNoteList :notes="notes" />
        </template>
      </details>
    </section>

    <section v-if="newer.length" class="detail-modal__section">
      <h3 class="detail-modal__section-title">{{ t('updates.newInUpdate') }}</h3>
      <ReleaseItem
        v-for="(release, index) in newer"
        :key="release.version"
        :release="release"
        :open="index === 0"
      />
      <p v-if="overview?.incomplete" class="detail-modal__hint">{{ t('updates.incomplete') }}</p>
    </section>

    <!-- Up to date, or just updated: the installed release is the news, so it is the one opened. -->
    <section v-if="others.length" class="detail-modal__section">
      <h3 class="detail-modal__section-title">{{ t('updates.alreadyInstalled') }}</h3>
      <ReleaseItem
        v-for="(release, index) in others"
        :key="release.version"
        :release="release"
        :open="!newer.length && index === 0"
      />
    </section>

    <p v-if="releases.length && !locale.startsWith('en')" class="detail-modal__hint">
      {{ t('updates.inEnglish') }}
    </p>

    <a
      class="release-link whats-new__all"
      :href="RELEASES_URL"
      target="_blank"
      rel="noopener noreferrer"
      >{{ t('updates.allReleases') }}</a
    >

    <section class="whats-new__support">
      <h3 class="detail-modal__section-title">{{ t('updates.support') }}</h3>
      <p>{{ t('updates.supportText') }}</p>
      <div class="whats-new__support-links">
        <a
          class="btn btn-outline-secondary btn-sm"
          :href="SPONSORS_URL"
          target="_blank"
          rel="noopener noreferrer"
        >
          <font-awesome-icon icon="heart" aria-hidden="true" />
          GitHub Sponsors
        </a>
        <a
          class="btn btn-outline-secondary btn-sm"
          :href="KOFI_URL"
          target="_blank"
          rel="noopener noreferrer"
        >
          <font-awesome-icon icon="mug-hot" aria-hidden="true" />
          Ko-fi
        </a>
      </div>
    </section>

    <template v-if="available" #footer>
      <a class="btn btn-primary" :href="UPDATING_URL" target="_blank" rel="noopener noreferrer">
        <font-awesome-icon icon="book" aria-hidden="true" />
        {{ t('updates.howToUpdate') }}
      </a>
    </template>
  </DetailModal>
</template>
