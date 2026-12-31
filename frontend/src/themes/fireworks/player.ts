import { FireworksSimulation, type Cue } from './simulation'

/** 30 a second is smooth enough for sparks, and half the work of 60. */
const FRAME_MS = 1000 / 30
/** A page that hung for a moment goes on from there instead of leaping ahead. */
const MAX_STEP_SECONDS = 0.1
/** Sparks are soft anyway: the sharpest screens gain nothing but work beyond this. */
const MAX_PIXEL_RATIO = 1.5

/** Runs fireworks on a canvas, drawing only while there is something in the sky. */
export class FireworksPlayer {
  private readonly simulation: FireworksSimulation
  private readonly context: CanvasRenderingContext2D | null
  private frame = 0
  private last = 0

  /** `onIdle` hears when the last spark is out. */
  constructor(
    private readonly canvas: HTMLCanvasElement,
    colors: readonly string[],
    private additive: boolean,
    private readonly onIdle: () => void,
  ) {
    this.simulation = new FireworksSimulation(colors)
    this.context = canvas.getContext('2d')
    this.resize()
  }

  recolor(colors: readonly string[], additive: boolean): void {
    this.simulation.recolor(colors)
    this.additive = additive
  }

  /** Fits the drawing to the size the canvas has on the page. */
  resize(): void {
    const { clientWidth, clientHeight } = this.canvas
    const ratio = Math.min(window.devicePixelRatio || 1, MAX_PIXEL_RATIO)
    this.canvas.width = Math.round(clientWidth * ratio)
    this.canvas.height = Math.round(clientHeight * ratio)
    this.context?.setTransform(ratio, 0, 0, ratio, 0, 0)
    this.simulation.resize(clientWidth, clientHeight)
  }

  play(cues: readonly Cue[]): void {
    if (!this.context) return
    this.simulation.play(cues)
    if (this.frame) return
    this.last = performance.now()
    this.frame = requestAnimationFrame(this.tick)
  }

  /** An empty sky at once. */
  stop(): void {
    cancelAnimationFrame(this.frame)
    this.frame = 0
    this.simulation.clear()
    this.context?.clearRect(0, 0, this.canvas.width, this.canvas.height)
    this.onIdle()
  }

  private readonly tick = (now: number): void => {
    this.frame = requestAnimationFrame(this.tick)
    const passed = now - this.last
    // A little early still counts, or a 60 Hz screen would skip two frames in three.
    if (passed < FRAME_MS - 4) return
    this.last = now
    this.simulation.step(Math.min(passed / 1000, MAX_STEP_SECONDS))
    this.simulation.draw(this.context!, this.additive)
    if (this.simulation.idle) this.stop()
  }
}
