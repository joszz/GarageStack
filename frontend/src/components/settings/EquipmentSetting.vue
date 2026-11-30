<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { useVehicleStore } from '@/stores/vehicle'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { EQUIPMENT, type Equipment } from '@/utils/equipment'
import SettingsToggle from '../SettingsToggle.vue'

// Kept on the vehicle rather than in the browser's settings: the API refuses the equipment's
// command for a car without it, whichever device sends it.
const props = defineProps<{ equipment: Equipment }>()

const { t } = useI18n()
const errorMessage = useErrorMessage()
const vehicleStore = useVehicleStore()

// The value being saved, shown until the save ends: then the switch shows what the vehicle holds,
// which flips it back by itself when saving failed.
const saving = ref<boolean | null>(null)
const error = ref<string | null>(null)

const enabled = computed({
  get: () =>
    saving.value ?? vehicleStore.activeVehicle?.[EQUIPMENT[props.equipment].field] ?? false,
  set: (value: boolean) => void save(value),
})

async function save(value: boolean) {
  const vin = vehicleStore.activeVin
  if (!vin || saving.value !== null) return
  error.value = null
  saving.value = value
  try {
    await vehicleStore.setEquipment(vin, props.equipment, value)
  } catch (e) {
    error.value = errorMessage(e)
  } finally {
    saving.value = null
  }
}
</script>

<template>
  <SettingsToggle
    v-model="enabled"
    :input-id="`settings-${EQUIPMENT[equipment].route}`"
    :label="t(`settings.${equipment}.label`)"
    :desc="t(`settings.${equipment}.desc`)"
    :disabled="saving !== null || !vehicleStore.activeVin"
  >
    <template #note>
      <p v-if="error" class="text-danger text-sm" role="alert">{{ error }}</p>
    </template>
  </SettingsToggle>
</template>
