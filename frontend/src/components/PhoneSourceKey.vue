<script setup lang="ts">
import { useI18n } from 'vue-i18n'
const { t } = useI18n()
</script>

<template>
  <span class="phone-source-key text-xs"
    ><span class="phone-source-key__swatch" aria-hidden="true" />{{
      t('dawarich.phonePoints')
    }}</span
  >
</template>

<!-- Every map imports this key, including the trip log without the full map stylesheet. -->
