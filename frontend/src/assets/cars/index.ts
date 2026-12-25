import type { CarModelId } from '@/stores/settingsShared'
import { CLASSIC } from './classic'
import { CYBERSTER } from './cyberster'
import type { CarDrawing } from './drawing'
import { HS } from './hs'
import { MG4 } from './mg4'
import { MG5 } from './mg5'
import { ZS_EV } from './zsEv'

export type { CarDrawing, CarOpening } from './drawing'

/**
 * Every car the app can draw.
 *
 * To add a model: draw it in a box of 108 by 208, filling its length, with the lamps at the front
 * corners. That box is what lines the car up with the light beams, the charging cable and the door
 * badges. Its sunroof is drawn apart, as not every car has one, and so are the parts that open, from
 * the measures of its doors, windows, bonnet and tailgate (openings.ts). Then give it an id in
 * CAR_MODEL_IDS (settingsShared) and a name in the locales. The picker shows three to a row.
 */
export const CAR_DRAWINGS: Readonly<Record<CarModelId, CarDrawing>> = {
  classic: CLASSIC,
  mg4: MG4,
  mg5: MG5,
  hs: HS,
  zsEv: ZS_EV,
  cyberster: CYBERSTER,
}

/** The shapes of a car, with the glass in its roof for one that has a sunroof. */
export function carMarkup({ markup, sunroof }: CarDrawing, hasSunroof: boolean): string {
  return hasSunroof ? markup + sunroof : markup
}
