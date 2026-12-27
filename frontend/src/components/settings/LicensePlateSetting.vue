<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRdwStore } from '@/stores/rdw'
import { useVehicleStore } from '@/stores/vehicle'
import { useSettingsDraft } from '@/composables/useSettingsDrafts'
import { formatPlate, normalizePlate } from '@/utils/licensePlate'
import SettingsToggle from '../SettingsToggle.vue'
import LicensePlateInput from './LicensePlateInput.vue'

// The car's Dutch plate, kept on the vehicle (the Worker looks it up) rather than in the
// browser's settings. Saved with the dialog's own Save, or removed by it when left empty. Saving looks
// it up at once, so the dashboard card fills straight away.
const { t } = useI18n()
const rdw = useRdwStore()
const vehicleStore = useVehicleStore()

// As written on the car, dashes and all; the API stores it without them.
const saved = computed(() => formatPlate(rdw.status?.licensePlate ?? ''))
const plate = ref(saved.value)

// Follows a plate saved elsewhere (another tab, a device) until the user starts typing here.
watch(saved, (value, previous) => {
  if (plate.value === previous) plate.value = value
})

const changed = computed(() => normalizePlate(plate.value) !== normalizePlate(saved.value))

async function save() {
  const vin = vehicleStore.activeVin
  if (!vin) return
  await rdw.setLicensePlate(vin, plate.value)
  plate.value = saved.value
}

function reset() {
  plate.value = saved.value
}

const { busy } = useSettingsDraft({ changed, save, reset })
</script>

<template>
  <!-- Stacked: the plate and its button are wider than the column the other controls share. -->
  <SettingsToggle
    class="settings-toggle--stacked"
    :label="t('settings.licensePlate.title')"
    :desc="t('settings.licensePlate.desc')"
  >
    <template #control>
      <div class="license-plate-form">
        <LicensePlateInput
          v-model="plate"
          :label="t('settings.licensePlate.label')"
          :placeholder="t('settings.licensePlate.placeholder')"
        />
        <button
          v-if="saved"
          type="button"
          class="btn btn-outline-secondary"
          :disabled="busy || !plate"
          @click="plate = ''"
        >
          {{ t('settings.licensePlate.clear') }}
        </button>
      </div>
    </template>
  </SettingsToggle>
</template>
