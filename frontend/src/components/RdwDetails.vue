<script setup lang="ts">
import '@/assets/rdw.css'
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRecallTexts } from '@/composables/useRecallTexts'
import { useRegistration } from '@/composables/useRegistration'
import type { RdwRecall } from '@/services/rdwApi'
import { formatDateTime } from '@/utils/format'
import type { BadgeVariant } from '@/utils/levels'
import DetailListItem from './DetailListItem.vue'
import RecallText from './RecallText.vue'
import StatusBadge from './StatusBadge.vue'

// Everything the RDW says about the car: the APK, the insurance and each open recall in full. What
// the dialog behind the dashboard's card and the planner's panel holds.
const { t } = useI18n()
const {
  plate,
  info,
  known,
  openRecalls,
  repairedRecalls,
  apkVariant,
  apkDate,
  apkDaysText,
  insurance,
  vehicleName,
  severityLabel,
} = useRegistration()
const { dutch, status: textStatus, translate, show, inDutch, linkFor } = useRecallTexts()

/** Whether the RDW's own words were asked for next to a translation. */
const original = ref(false)
const shown = (text: string) => (original.value ? inDutch(text) : show(text))

const textsNote = computed(() => {
  if (textStatus.value !== 'translated') return t('rdw.dutchTexts')
  return original.value ? t('rdw.dutchTexts') : t('rdw.translatedTexts')
})

const SEVERITY_VARIANTS: Record<string, BadgeVariant> = {
  ERN: 'danger',
  GEM: 'warning',
  NNB: 'secondary',
}

function severityVariant(recall: RdwRecall): BadgeVariant {
  return SEVERITY_VARIANTS[recall.severity ?? ''] ?? 'secondary'
}

const fetchedAt = computed(() =>
  info.value?.fetchedAt ? t('rdw.fetchedAt', { time: formatDateTime(info.value.fetchedAt) }) : null,
)
</script>

<template>
  <div>
    <p v-if="info && !info.found" class="card-info-desc">
      {{ t('rdw.notFound', { plate }) }}
    </p>

    <template v-if="known">
      <div class="detail-list">
        <DetailListItem
          icon="calendar-check"
          :label="t('rdw.apkExpires')"
          :value="apkDate ? `${apkDate} · ${apkDaysText}` : t('rdw.apkUnknown')"
          :alert="apkVariant === 'warning' || apkVariant === 'danger'"
        />
        <DetailListItem
          icon="shield-halved"
          :label="t('rdw.insurance')"
          :value="insurance"
          :alert="known.wamInsured === false"
        />
        <DetailListItem
          v-if="vehicleName"
          icon="car"
          :label="t('rdw.registeredAs')"
          :value="`${vehicleName} · ${plate}`"
        />
      </div>

      <div class="detail-modal__section-title mt-3">{{ t('rdw.openRecallsTitle') }}</div>
      <p v-if="openRecalls.length === 0" class="card-info-desc">{{ t('rdw.noOpenRecalls') }}</p>
      <article v-for="recall in openRecalls" :key="recall.code" class="rdw-recall">
        <div class="rdw-recall__header">
          <font-awesome-icon icon="triangle-exclamation" class="rdw-recall__icon" />
          <span class="rdw-recall__code">{{ recall.code }}</span>
          <StatusBadge v-if="severityLabel(recall)" :variant="severityVariant(recall)">
            {{ severityLabel(recall) }}
          </StatusBadge>
        </div>
        <p v-if="recall.defect" class="rdw-recall__text">
          <RecallText :content="shown(recall.defect)" />
        </p>
        <dl class="rdw-recall__details">
          <template v-if="recall.risk">
            <dt>{{ t('rdw.recallRisk') }}</dt>
            <dd><RecallText :content="shown(recall.risk)" /></dd>
          </template>
          <template v-if="recall.repair">
            <dt>{{ t('rdw.recallRepair') }}</dt>
            <dd><RecallText :content="shown(recall.repair)" /></dd>
          </template>
        </dl>
        <a
          v-if="!dutch && textStatus === 'original' && recall.defect"
          class="rdw-recall__translate"
          :href="linkFor(recall)"
          target="_blank"
          rel="noopener noreferrer"
          >{{ t('rdw.translateWithGoogle') }}</a
        >
      </article>

      <template v-if="repairedRecalls.length > 0">
        <div class="detail-modal__section-title mt-3">{{ t('rdw.repairedTitle') }}</div>
        <div class="detail-list">
          <DetailListItem
            v-for="recall in repairedRecalls"
            :key="recall.code"
            icon="check"
            :label="recall.defect ? shown(recall.defect).text : t('rdw.repaired')"
            :value="recall.code"
          />
        </div>
      </template>

      <div v-if="known.recalls.length > 0" class="rdw-details__texts">
        <p class="rdw-details__meta">{{ textsNote }}</p>
        <button
          v-if="textStatus === 'offered' || textStatus === 'translating'"
          type="button"
          class="btn btn-sm btn-outline-secondary"
          :disabled="textStatus === 'translating'"
          @click="translate"
        >
          {{ textStatus === 'translating' ? t('rdw.translating') : t('rdw.translate') }}
        </button>
        <button
          v-else-if="textStatus === 'translated'"
          type="button"
          class="btn btn-sm btn-outline-secondary"
          @click="original = !original"
        >
          {{ original ? t('rdw.showTranslation') : t('rdw.showOriginal') }}
        </button>
      </div>
    </template>

    <p v-if="fetchedAt" class="rdw-details__meta">{{ fetchedAt }} · {{ t('rdw.source') }}</p>
    <p v-if="info?.lastError" class="rdw-details__meta text-danger" :title="info.lastError">
      {{ t('rdw.lastAttemptFailed') }}
    </p>
  </div>
</template>
