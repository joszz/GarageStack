<script setup lang="ts">
import '@/assets/listDetail.css'

// A row of the trip log while its trips load: from and to on the second line, as TripLogItem.
</script>

<template>
  <li class="list-row list-row-skel">
    <div class="list-row__select">
      <span class="skeleton list-row-skel__icon"></span>
      <span class="list-row__when">
        <span class="skeleton list-row__date list-row-skel__date">&nbsp;</span>
        <span class="skeleton text-xs list-row-skel__time">&nbsp;</span>
      </span>
      <span class="skeleton list-row__value list-row-skel__value">&nbsp;</span>
      <span class="list-row__line">
        <span class="skeleton skeleton--text-md list-row-skel__line">&nbsp;</span>
        <font-awesome-icon icon="arrow-right" class="list-row-skel__arrow" />
        <span class="skeleton skeleton--text-md list-row-skel__line">&nbsp;</span>
      </span>
      <font-awesome-icon icon="chevron-right" class="list-row__chevron" />
    </div>
  </li>
</template>
