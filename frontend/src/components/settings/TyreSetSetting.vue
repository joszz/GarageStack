<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useVehicleStore } from '@/stores/vehicle'
import { useFeaturesStore } from '@/stores/features'
import { useConnection } from '@/composables/useConnection'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { maintenanceApi, type MaintenanceItem } from '@/services/maintenanceApi'
import { tyreSetApi, type TyreSet, type VehicleTyreSet } from '@/services/tyreSetApi'
import SettingsSelect, { type SettingsSelectOption } from '../SettingsSelect.vue'

// The tyres on the car, for the reminder to swap them when the coming week turns. The reminder
// needs the forecast, so without it there is nothing to set.
type FittedChoice = TyreSet | 'unknown'

const { t } = useI18n()
const vehicleStore = useVehicleStore()
const features = useFeaturesStore()
const connection = useConnection()
const errorMessage = useErrorMessage()

const tyres = ref<VehicleTyreSet | null>(null)
const items = ref<MaintenanceItem[]>([])
const saving = ref(false)
const error = ref<string | null>(null)

async function load() {
  const vin = vehicleStore.activeVin
  tyres.value = null
  items.value = []
  error.value = null
  if (!vin) return
  try {
    const [set, list] = await Promise.all([tyreSetApi.get(vin), maintenanceApi.list(vin)])
    // An answer for a car switched away from meanwhile is not kept.
    if (vin !== vehicleStore.activeVin) return
    tyres.value = set
    items.value = list
  } catch (e) {
    if (vin === vehicleStore.activeVin) error.value = errorMessage(e)
  }
}

onMounted(() => {
  void features.load()
  void load()
})
watch(() => vehicleStore.activeVin, load)

async function save(fitted: TyreSet | null, logItemId: number | null) {
  const vin = vehicleStore.activeVin
  if (!vin || saving.value) return
  saving.value = true
  error.value = null
  try {
    const saved = await tyreSetApi.save(vin, fitted, logItemId)
    if (vin === vehicleStore.activeVin) tyres.value = saved
  } catch (e) {
    if (vin === vehicleStore.activeVin) error.value = errorMessage(e)
  } finally {
    saving.value = false
  }
}

const fitted = computed((): FittedChoice => tyres.value?.fitted ?? 'unknown')
const logItem = computed((): string =>
  tyres.value?.logItemId == null ? 'none' : String(tyres.value.logItemId),
)

function chooseFitted(choice: FittedChoice) {
  void save(choice === 'unknown' ? null : choice, tyres.value?.logItemId ?? null)
}

function chooseLogItem(choice: string) {
  void save(tyres.value?.fitted ?? null, choice === 'none' ? null : Number(choice))
}

// Computed so the labels follow a language switch made in this same dialog.
const fittedOptions = computed((): SettingsSelectOption<FittedChoice>[] => [
  { value: 'unknown', label: t('tyreSet.unknown') },
  { value: 'summer', label: t('tyreSet.summer') },
  { value: 'winter', label: t('tyreSet.winter') },
  { value: 'all-season', label: t('tyreSet.allSeason') },
])

const logOptions = computed((): SettingsSelectOption<string>[] => [
  { value: 'none', label: t('tyreSet.logNone') },
  ...items.value.map((item) => ({ value: String(item.id), label: item.name })),
])

const disabled = computed(() => saving.value || !tyres.value || !connection.reachable)
</script>

<template>
  <template v-if="features.weather">
    <SettingsSelect
      id="settings-tyre-set"
      :model-value="fitted"
      :label="t('tyreSet.title')"
      :desc="t('tyreSet.desc')"
      :options="fittedOptions"
      :disabled="disabled"
      @update:model-value="chooseFitted"
    >
      <template #note>
        <p v-if="error" class="text-danger text-sm" role="alert">{{ error }}</p>
      </template>
    </SettingsSelect>
    <SettingsSelect
      v-if="fitted !== 'all-season'"
      id="settings-tyre-log"
      :model-value="logItem"
      :label="t('tyreSet.logTitle')"
      :desc="t('tyreSet.logDesc')"
      :options="logOptions"
      :disabled="disabled"
      @update:model-value="chooseLogItem"
    />
  </template>
</template>
