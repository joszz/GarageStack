/**
 * A car seen from above, nose up, as the dashboard, the map's live marker and the settings all draw
 * it. Its shapes take their colours from the .car-svg-* classes in main.css: `body` is the first
 * paint, `accent` (roof and bonnet) the second, and the rest are the same on every paint.
 */
export interface CarDrawing {
  viewBox: string
  markup: string
  /**
   * The glass in its roof, drawn over the rest for a car that has a sunroof. Empty for a car drawn
   * with its roof down.
   */
  sunroof: string
  /** Where its axles lie down the dashboard's diagram (0 to 480), for the dots at the wheels. */
  axles: { front: number; rear: number }
}

/**
 * The box of the MG models, which GarageStack drew itself. Each is centred on 0,0, as long as the
 * box allows and a little wider than life, so its flanks show at the size of the map's marker.
 */
export const CENTRED_BOX = '-54 -104 108 208'

/** The parts on a centred car's right, and the same ones on its left. */
export const bothSides = (right: string) =>
  `<g>${right}</g>\n  <g transform="scale(-1 1)">${right}</g>`
