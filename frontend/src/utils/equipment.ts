/**
 * Equipment the user says the car has or lacks, which wins over what its codes report: the
 * Vehicle field that holds the answer, and the API route it is saved on.
 */
export const EQUIPMENT = {
  powerTailgate: { field: 'hasPowerTailgate', route: 'power-tailgate' },
  steeringWheelHeating: { field: 'hasSteeringWheelHeating', route: 'steering-wheel-heating' },
  sunroof: { field: 'hasSunroof', route: 'sunroof' },
} as const

export type Equipment = keyof typeof EQUIPMENT
