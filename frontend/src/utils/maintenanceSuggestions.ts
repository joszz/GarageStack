import type { VehicleType } from '@/services/vehicleApi'

/** Services most cars need, for someone who starts their list. How often is for the driver to say. */
const SUGGESTIONS = [
  'tyreRotation',
  'brakeFluid',
  'cabinFilter',
  'engineOil',
  'airConditioning',
  'wipers',
  'battery12v',
  'coolant',
] as const

/**
 * The names of the services to suggest for a car: not the ones it keeps already, and no engine oil
 * for a car without an engine.
 */
export function maintenanceSuggestions(
  vehicleType: VehicleType,
  existing: readonly string[],
  t: (key: string) => string,
): string[] {
  const kept = new Set(existing.map((name) => name.trim().toLocaleLowerCase()))
  return SUGGESTIONS.filter((key) => key !== 'engineOil' || vehicleType !== 'bev')
    .map((key) => t(`maintenance.suggestions.${key}`))
    .filter((name) => !kept.has(name.toLocaleLowerCase()))
}
