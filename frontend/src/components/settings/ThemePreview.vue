<script setup lang="ts">
import { onMounted, ref, watch } from 'vue'
import type { Theme } from '@/stores/settingsShared'
import type { ThemeDefinition } from '@/themes/format'
import { setThemeTokens } from '@/utils/theme'

// A page in miniature, drawn in a theme's own colours: data-theme gives this element the base
// theme's tokens whatever the page is in, and the theme's own go over them.
const props = defineProps<{ base: Theme; tokens?: ThemeDefinition['tokens'] }>()

const root = ref<HTMLElement | null>(null)
const paint = () => root.value && setThemeTokens(root.value, props.tokens ?? {})
onMounted(paint)
watch(() => props.tokens, paint)
</script>

<template>
  <span ref="root" class="theme-preview" :data-theme="base" aria-hidden="true">
    <span class="theme-preview__card">
      <span class="theme-preview__title" />
      <span class="theme-preview__line" />
      <span class="theme-preview__button" />
    </span>
    <span class="theme-preview__bars">
      <span class="theme-preview__bar" />
      <span class="theme-preview__bar" />
      <span class="theme-preview__bar" />
    </span>
  </span>
</template>
