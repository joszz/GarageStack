<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { initialsOf } from '@/utils/avatar'

// The account's initials in a circle of its colour (useAvatarPaint); the user icon for a name
// without a letter. Decoration only: the name always stands beside it.

const props = defineProps<{
  name: string
  large?: boolean
}>()

const { locale } = useI18n()

const initials = computed(() => initialsOf(props.name, locale.value))
</script>

<template>
  <span class="user-avatar" :class="{ 'user-avatar--large': large }" aria-hidden="true">
    <template v-if="initials">{{ initials }}</template>
    <font-awesome-icon v-else icon="user" />
  </span>
</template>
