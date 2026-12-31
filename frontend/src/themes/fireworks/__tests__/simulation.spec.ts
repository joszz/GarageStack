import { describe, expect, it, vi } from 'vitest'
import { BURSTS, FireworksSimulation, type Cue } from '../simulation'

const COLORS = ['#f5d27a', '#4fd8c4', '#ff6f9c']

function sky(cues: Cue[] = [], width = 1200, height = 800) {
  let seed = 7
  // The same "random" numbers on every run.
  const random = () => (seed = (seed * 16807) % 2147483647) / 2147483647
  const simulation = new FireworksSimulation(COLORS, random)
  simulation.resize(width, height)
  simulation.play(cues)
  return simulation
}

const run = (simulation: FireworksSimulation, seconds: number) => {
  for (let i = 0; i < Math.round(seconds * 30); i++) simulation.step(1 / 30)
}

function fakeCanvas() {
  const points: [number, number][] = []
  const lines: [number, number][] = []
  return {
    points,
    lines,
    context: {
      clearRect: vi.fn<() => void>(),
      beginPath: vi.fn<() => void>(),
      stroke: vi.fn<() => void>(),
      moveTo: (x: number, y: number) => lines.push([x, y]),
      lineTo: (x: number, y: number) => points.push([x, y]),
      globalCompositeOperation: '',
    } as unknown as CanvasRenderingContext2D,
  }
}

describe('FireworksSimulation', () => {
  it('is idle until there is something to show', () => {
    expect(sky().idle).toBe(true)
    expect(sky([{ at: 3 }]).idle).toBe(false)
  })

  it.each(BURSTS)('sends up a rocket that bursts as a %s, and burns out', (burst) => {
    const simulation = sky([{ at: 0, burst }])
    run(simulation, 0.5)
    const climbing = simulation.sparkCount
    run(simulation, 1)

    expect(climbing).toBeGreaterThan(0)
    expect(simulation.sparkCount).toBeGreaterThan(40)
    run(simulation, 4)
    expect(simulation.idle).toBe(true)
  })

  it('starts a cue at its time, counted from when the show was added', () => {
    const simulation = sky()
    run(simulation, 5)
    simulation.play([{ at: 1, text: '1' }])
    run(simulation, 0.9)
    expect(simulation.sparkCount).toBe(0)

    run(simulation, 0.2)
    expect(simulation.sparkCount).toBeGreaterThan(0)
  })

  it('spells digits around the middle of the sky, and inside it on a narrow phone', () => {
    const simulation = sky([{ at: 0, text: '2027' }], 320, 640)
    run(simulation, 1.5)
    const { context, points } = fakeCanvas()
    simulation.draw(context, true)

    const xs = points.map(([x]) => x)
    expect(Math.min(...xs)).toBeGreaterThan(0)
    expect(Math.max(...xs)).toBeLessThan(320)
    expect((Math.min(...xs) + Math.max(...xs)) / 2).toBeCloseTo(160, -1)
  })

  // A canvas draws nothing at all for a line of no length: the digits stayed invisible.
  it('draws a spark that stands still', () => {
    const simulation = sky([{ at: 0, text: '8' }])
    run(simulation, 1.5)
    const { context, points, lines } = fakeCanvas()
    simulation.draw(context, true)

    expect(points.length).toBeGreaterThan(20)
    points.forEach((point, i) => expect(point).not.toEqual(lines[i]))
  })

  it('shows digits for as long as they are asked to last', () => {
    const simulation = sky([{ at: 0, text: '9', lasts: 1 }])
    run(simulation, 0.8)
    expect(simulation.idle).toBe(false)
    run(simulation, 0.4)
    expect(simulation.idle).toBe(true)
  })

  it('adds the colours up on a dark page only', () => {
    const { context } = fakeCanvas()
    sky().draw(context, true)
    expect(context.globalCompositeOperation).toBe('lighter')
    sky().draw(context, false)
    expect(context.globalCompositeOperation).toBe('source-over')
  })

  it('keeps the number of sparks within what a phone can draw', () => {
    const simulation = sky(Array.from({ length: 40 }, () => ({ at: 0 })))
    run(simulation, 1.4)
    expect(simulation.sparkCount).toBeLessThanOrEqual(900)
  })

  it('empties the sky at once', () => {
    const simulation = sky([{ at: 0 }, { at: 9 }])
    run(simulation, 1)
    simulation.clear()
    expect(simulation.idle).toBe(true)
  })
})
