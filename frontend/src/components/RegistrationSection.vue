<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import DetailModal from '@/components/DetailModal.vue'
import PlannerDateTile from '@/components/PlannerDateTile.vue'
import PlannerRow from '@/components/PlannerRow.vue'
import PlannerSection from '@/components/PlannerSection.vue'
import RdwDetails from '@/components/RdwDetails.vue'
import RecallText from '@/components/RecallText.vue'
import StatusBadge from '@/components/StatusBadge.vue'
import { useRecallTexts, type RecallText as Shown } from '@/composables/useRecallTexts'
import { useRegistration } from '@/composables/useRegistration'
import type { RdwRecall } from '@/services/rdwApi'
import { parseLocalDate } from '@/utils/period'

// The planner's registration panel: the APK, the recalls and the insurance of a car with a Dutch
// plate. Each row opens the dialog that has it all, and so does the APK in the agenda.
const { t } = useI18n()
const { plate, known, openRecalls, value, note, apkVariant, apkDate, insurance, severityLabel } =
  useRegistration()
const { show } = useRecallTexts()

const detailOpen = ref(false)
const apkDay = computed(() => parseLocalDate(known.value?.apkExpiresOn))

// On record is as it should be; what the RDW does not say is neither good nor bad.
const insuranceVariant = computed(() => {
  const insured = known.value?.wamInsured
  if (insured === true) return 'success'
  return insured === false ? 'danger' : 'secondary'
})

// What is wrong, in the reader's language. Where only the RDW's Dutch is to be had, its code and
// how serious it is say more; the dialog has the text, with a way to translate it.
function summary(recall: RdwRecall): Shown {
  const defect = recall.defect ? show(recall.defect) : null
  if (defect && !defect.lang) return defect
  return { text: [recall.code, severityLabel(recall)].filter(Boolean).join(' · ') }
}

function openDetail() {
  detailOpen.value = true
}

defineExpose({ openDetail })
</script>

<template>
  <PlannerSection
    :title="t('planner.registration')"
    icon="clipboard-check"
    :summary="plate ?? undefined"
  >
    <ul class="planner-list">
      <template v-if="known">
        <PlannerRow opens @open="openDetail">
          <template #tile>
            <PlannerDateTile v-if="apkDay" :at="apkDay" />
            <font-awesome-icon v-else icon="clipboard-check" />
          </template>
          <span class="planner-row__heading">
            <span class="planner-row__title">{{ t('rdw.apkExpires') }}</span>
            <StatusBadge v-if="apkVariant" :variant="apkVariant">{{ value }}</StatusBadge>
          </span>
          <span class="planner-row__detail">{{ apkDate ?? t('rdw.apkUnknown') }}</span>
        </PlannerRow>
        <PlannerRow opens :warns="openRecalls.length > 0" @open="openDetail">
          <template #tile><font-awesome-icon icon="triangle-exclamation" /></template>
          <span class="planner-row__title">{{ note }}</span>
          <template v-if="openRecalls.length > 0">
            <span
              v-for="recall in openRecalls"
              :key="recall.code"
              class="planner-row__detail planner-row__detail--clamped"
              ><RecallText :content="summary(recall)"
            /></span>
          </template>
          <span v-else class="planner-row__detail">{{ t('rdw.noOpenRecalls') }}</span>
        </PlannerRow>
        <PlannerRow opens @open="openDetail">
          <template #tile><font-awesome-icon icon="shield-halved" /></template>
          <span class="planner-row__heading">
            <span class="planner-row__title">{{ t('rdw.insurance') }}</span>
            <StatusBadge :variant="insuranceVariant">{{ insurance }}</StatusBadge>
          </span>
        </PlannerRow>
      </template>
      <!-- Not asked yet, or a plate the RDW does not know: the dialog says what to do about it. -->
      <PlannerRow v-else opens @open="openDetail">
        <template #tile><font-awesome-icon icon="clipboard-check" /></template>
        <span class="planner-row__title">{{ value }}</span>
        <span v-if="note" class="planner-row__detail">{{ note }}</span>
      </PlannerRow>
    </ul>

    <DetailModal :open="detailOpen" :title="t('rdw.title')" @close="detailOpen = false">
      <RdwDetails />
    </DetailModal>
  </PlannerSection>
</template>
