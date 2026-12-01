<script setup lang="ts">
import '@/assets/carDiagram.css'
</script>

<template>
  <div class="tyre-diagram">
    <div class="tyre-skel__title skeleton skeleton--text skeleton--text-sm"></div>
    <div class="tyre-diagram__wrap">
      <div class="tyre-skel__car skeleton"></div>
    </div>
    <div class="tyre-skel__legend">
      <div class="skeleton skeleton--text tyre-skel__legend-item"></div>
      <div class="skeleton skeleton--text tyre-skel__legend-item"></div>
      <div class="skeleton skeleton--text tyre-skel__legend-item"></div>
    </div>
  </div>
</template>
