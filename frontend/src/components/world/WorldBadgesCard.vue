<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import type { WorldFeat } from '@/services/worldApi'
import { useWorldText } from '@/composables/useWorldText'
import DetailModal from '@/components/DetailModal.vue'
import WorldBadge from './WorldBadge.vue'

// The badges the car earned, and no others: what it might earn next is for it to find out, not a
// list to work through.
const props = defineProps<{ feats: readonly WorldFeat[] }>()

const { t } = useI18n()
const { badgeName, badgeHow, day, inMyUnits } = useWorldText()

const badges = computed(() => props.feats.filter(inMyUnits))
const open = ref<WorldFeat | null>(null)
</script>

<template>
  <section class="world-card">
    <h2 class="card-title">
      <font-awesome-icon icon="award" />
      {{ t('world.badgesTitle') }}
    </h2>
    <p v-if="badges.length === 0" class="text-muted">{{ t('world.badgesEmpty') }}</p>
    <ul v-else class="world-badges">
      <li v-for="feat in badges" :key="`${feat.kind}-${feat.value}`">
        <button type="button" class="world-badges__item" @click="open = feat">
          <WorldBadge :feat="feat" />
          <span class="world-badges__name">{{ badgeName(feat) }}</span>
        </button>
      </li>
    </ul>

    <DetailModal :open="open !== null" :title="open ? badgeName(open) : ''" @close="open = null">
      <article v-if="open" class="badge-detail">
        <WorldBadge class="badge-detail__badge" :feat="open" />
        <p>{{ badgeHow(open) }}</p>
        <dl class="town-detail__facts">
          <div>
            <dt>{{ t('world.badge.when') }}</dt>
            <dd>{{ open.earnedOn ? day(open.earnedOn) : t('world.badge.before') }}</dd>
          </div>
          <div v-if="open.town">
            <dt>{{ t('world.badge.where') }}</dt>
            <dd>{{ open.town }}</dd>
          </div>
        </dl>
        <RouterLink
          v-if="open.tripId !== null && open.tripStartedAt"
          class="btn btn-outline-secondary"
          :to="{ name: 'map', query: { trip: open.tripId, at: open.tripStartedAt } }"
        >
          <font-awesome-icon icon="route" />{{ t('world.badge.trip') }}
        </RouterLink>
      </article>
    </DetailModal>
  </section>
</template>
