import type { Component } from 'vue'
import type { CardId } from './registry'
import ClimateScheduleSummaryCard from '@/components/ClimateScheduleSummaryCard.vue'
import FavouriteRoutesCard from '@/components/FavouriteRoutesCard.vue'
import MaintenanceSummaryCard from '@/components/MaintenanceSummaryCard.vue'
import RdwCard from '@/components/RdwCard.vue'

/**
 * The cards that are a component of their own and read what they show from a store, so the
 * dashboard hands them nothing. A new card goes here. The others get their readings as props from
 * DashboardCardContent.
 *
 * Beside the registry rather than in it: the settings store reads the registry on every page, the
 * sign-in page included, and would bring each card along.
 */
export const CARD_COMPONENTS: Partial<Record<CardId, Component>> = {
  maintenance: MaintenanceSummaryCard,
  rdw: RdwCard,
  climateSchedule: ClimateScheduleSummaryCard,
  favouriteRoutes: FavouriteRoutesCard,
}
