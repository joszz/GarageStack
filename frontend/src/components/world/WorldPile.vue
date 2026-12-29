<script setup lang="ts" generic="T">
import { useI18n } from 'vue-i18n'

// What does not show yet of the badges or stamps, lying on one another as a pile that says how many
// there are. Pressed, it gives way to all of them, and a button to put them back (usePile).
const open = defineModel<boolean>('open', { required: true })
defineProps<{
  items: readonly T[]
  /** How many there are, such as "7 more towns". */
  label: string
}>()

const { t } = useI18n()
/** As many as make a pile: the count is in words. */
const ON_TOP = 3
</script>

<template>
  <button type="button" class="world-pile" :aria-expanded="open" @click="open = !open">
    <template v-if="open">{{ t('world.fewer') }}</template>
    <template v-else>
      <span class="world-pile__items" aria-hidden="true">
        <span v-for="(item, i) in items.slice(0, ON_TOP)" :key="i" class="world-pile__item">
          <slot :item="item" />
        </span>
      </span>
      <span class="world-pile__label">{{ label }}</span>
    </template>
    <font-awesome-icon
      icon="chevron-down"
      class="world-pile__chevron"
      :class="{ 'world-pile__chevron--open': open }"
      aria-hidden="true"
    />
  </button>
</template>
