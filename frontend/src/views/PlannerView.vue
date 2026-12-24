<script setup lang="ts">
import '@/assets/planner.css'
import { computed, nextTick, onMounted, useTemplateRef, watch } from 'vue'
import { useRoute } from 'vue-router'
import { useI18n } from 'vue-i18n'
import { useVehicleStore } from '@/stores/vehicle'
import { useMaintenanceStore } from '@/stores/maintenance'
import { useClimateSchedulesStore } from '@/stores/climateSchedules'
import { useRdwStore } from '@/stores/rdw'
import { useRemindersStore } from '@/stores/reminders'
import ViewHeader from '@/components/ViewHeader.vue'
import AddIcon from '@/components/AddIcon.vue'
import PlannerAgenda from '@/components/PlannerAgenda.vue'
import PlannerWeek from '@/components/PlannerWeek.vue'
import ClimateScheduleSection from '@/components/ClimateScheduleSection.vue'
import MaintenanceSection from '@/components/MaintenanceSection.vue'
import RegistrationSection from '@/components/RegistrationSection.vue'
import RemindersSection from '@/components/RemindersSection.vue'
import { useRegistration } from '@/composables/useRegistration'
import { useConnection } from '@/composables/useConnection'
import { buildAgenda, type AgendaEntry } from '@/utils/agenda'

// What is planned for the car: the climate schedules, the maintenance items and the driver's own
// reminders, each in a panel of its own, and before them what comes up next of all, with the APK. Each section loads and
// keeps its own; the agenda reads what they hold.

const { t } = useI18n()
const route = useRoute()
const vehicleStore = useVehicleStore()
const maintenance = useMaintenanceStore()
const schedules = useClimateSchedulesStore()
const rdw = useRdwStore()
const reminders = useRemindersStore()
// Adding needs the server, and a car to add to.
const connection = useConnection()

const climateSection = useTemplateRef<InstanceType<typeof ClimateScheduleSection>>('climateSection')
const maintenanceSection =
  useTemplateRef<InstanceType<typeof MaintenanceSection>>('maintenanceSection')
const remindersSection = useTemplateRef<InstanceType<typeof RemindersSection>>('remindersSection')
const registrationSection =
  useTemplateRef<InstanceType<typeof RegistrationSection>>('registrationSection')
const { plate } = useRegistration()

// The APK date comes with the plate, where the deployment looks plates up.
watch(
  () => vehicleStore.activeVin,
  (vin) => {
    if (vin) void rdw.ensureLoaded(vin)
  },
  { immediate: true },
)

const agenda = computed(() =>
  buildAgenda({
    schedules: schedules.schedules,
    items: maintenance.items,
    reminders: reminders.reminders,
    apkExpiresOn: rdw.hasPlate && rdw.status?.info?.found ? rdw.status.info.apkExpiresOn : null,
  }),
)

function select(entry: AgendaEntry) {
  if (entry.kind === 'climate') climateSection.value?.openEdit(entry.schedule)
  else if (entry.kind === 'maintenance') maintenanceSection.value?.openDetail(entry.item)
  else if (entry.kind === 'reminder') remindersSection.value?.openEdit(entry.reminder)
  else registrationSection.value?.openDetail()
}

// Arrived from an old address (/maintenance, /climate-schedules) or a link to one section: that
// section comes into view. After the app's own scroll to the top on every new page.
onMounted(async () => {
  if (!route.hash) return
  await nextTick()
  document.getElementById(route.hash.slice(1))?.scrollIntoView()
})
</script>

<template>
  <div class="view-container">
    <ViewHeader :title="t('planner.title')" :subtitle="t('planner.subtitle')">
      <!-- Where every page keeps its buttons; on a phone they are icons in the top bar, told apart
           by what each adds. -->
      <template v-if="connection.reachable" #actions>
        <button
          type="button"
          class="btn btn-primary"
          :disabled="!vehicleStore.activeVin"
          :title="t('climateSchedules.addSchedule')"
          @click="climateSection?.openAdd()"
        >
          <AddIcon icon="calendar-days" /><span class="btn__label">{{
            t('climateSchedules.addSchedule')
          }}</span>
        </button>
        <button
          type="button"
          class="btn btn-primary"
          :disabled="!vehicleStore.activeVin"
          :title="t('maintenance.addItem')"
          @click="maintenanceSection?.openAdd()"
        >
          <AddIcon icon="screwdriver-wrench" /><span class="btn__label">{{
            t('maintenance.addItem')
          }}</span>
        </button>
        <button
          type="button"
          class="btn btn-primary"
          :disabled="!vehicleStore.activeVin"
          :title="t('reminders.add')"
          @click="remindersSection?.openAdd()"
        >
          <AddIcon icon="note-sticky" /><span class="btn__label">{{ t('reminders.add') }}</span>
        </button>
      </template>
      <template #about>
        <div class="card-info-sections">
          <p class="card-info-desc">{{ t('planner.subtitle') }}</p>
          <div class="card-info-section">
            <p class="card-info-section__title">
              <font-awesome-icon icon="calendar-days" />
              {{ t('climateSchedules.title') }}
            </p>
            <p class="card-info-desc">{{ t('climateSchedules.subtitle') }}</p>
          </div>
          <div class="card-info-section">
            <p class="card-info-section__title">
              <font-awesome-icon icon="screwdriver-wrench" />
              {{ t('maintenance.title') }}
            </p>
            <p class="card-info-desc">{{ t('maintenance.subtitle') }}</p>
          </div>
          <div class="card-info-section">
            <p class="card-info-section__title">
              <font-awesome-icon icon="note-sticky" />
              {{ t('reminders.title') }}
            </p>
            <p class="card-info-desc">{{ t('reminders.subtitle') }}</p>
          </div>
        </div>
      </template>
    </ViewHeader>

    <PlannerWeek
      id="week"
      :vin="vehicleStore.activeVin"
      :entries="agenda"
      :schedules="schedules.schedules"
      @select="select"
    />
    <div class="planner">
      <PlannerAgenda :entries="agenda" :license-plate="plate" @select="select" />
      <ClimateScheduleSection id="climate" ref="climateSection" />
      <MaintenanceSection id="maintenance" ref="maintenanceSection" />
      <RemindersSection id="reminders" ref="remindersSection" />
      <RegistrationSection v-if="rdw.hasPlate" id="registration" ref="registrationSection" />
    </div>
  </div>
</template>
