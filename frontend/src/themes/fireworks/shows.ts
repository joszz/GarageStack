import type { Cue } from './simulation'

// What goes up when. Never more than two bursts in the same second: a page must not flash more
// than three times in one (WCAG 2.3.1).

/** The page opens with it, and so does picking the theme. */
export const OPENING: readonly Cue[] = [
  { at: 0.3, x: 0.3, y: 0.24, burst: 'peony' },
  { at: 0.9, x: 0.74, y: 0.18, burst: 'crackle' },
  { at: 2, x: 0.52, y: 0.3, burst: 'willow' },
]

/** One or two rockets, for now and then behind the page. */
export function ambient(random: () => number = Math.random): Cue[] {
  return random() < 0.6 ? [{ at: 0 }] : [{ at: 0 }, { at: 0.8 }]
}

/** For whoever asks for fireworks, with the year where it is the season. */
export function onRequest(year: number | null): Cue[] {
  const cues: Cue[] = [
    { at: 0, x: 0.22, y: 0.26, burst: 'peony' },
    { at: 0.6, x: 0.78, y: 0.22, burst: 'ring' },
    { at: 1.5, x: 0.4, y: 0.16, burst: 'crackle' },
    { at: 2.1, x: 0.64, y: 0.34, burst: 'willow' },
    { at: 3, x: 0.14, y: 0.4, burst: 'ring' },
    { at: 3.6, x: 0.88, y: 0.38, burst: 'peony' },
  ]
  return year === null ? cues : [...cues, { at: 4.8, text: String(year) }]
}

/** The turn of the year: the year itself, twice, with half a minute of fireworks around it. */
export function midnight(year: number): Cue[] {
  const rockets = Array.from({ length: 34 }, (_, i): Cue => ({ at: 1.5 + i * 0.75 }))
  return [{ at: 0, text: String(year) }, ...rockets, { at: 28, text: String(year) }]
}

/** The last seconds of the year, counted down in sparks. */
export function countdown(secondsLeft: number): Cue[] {
  return [{ at: 0, text: String(secondsLeft), lasts: 1.05 }]
}
