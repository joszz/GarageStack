import { dotsOf } from './digits'

/** How a rocket bursts. */
export const BURSTS = ['peony', 'ring', 'willow', 'crackle'] as const
export type Burst = (typeof BURSTS)[number]

/** One thing to happen in a show. */
export interface Cue {
  /** Seconds from the start of the show. */
  at: number
  /** Where it bursts, as shares of the sky's width and height; somewhere in the upper half when left out. */
  x?: number
  y?: number
  burst?: Burst
  /** Digits the sparks form, instead of a burst. */
  text?: string
  /** How long the digits last, in seconds; about three when left out. */
  lasts?: number
}

/** A dot of light. It draws as a short line along the way it goes. */
interface Spark {
  x: number
  y: number
  vx: number
  vy: number
  age: number
  life: number
  size: number
  color: string
  /** How fast the air slows it, per second. */
  drag: number
  gravity: number
  /** Seconds of flight its tail shows. */
  tail: number
  twinkles: boolean
  /** The place in a digit it flies to and holds, with where it came from. */
  home?: { fromX: number; fromY: number; x: number; y: number }
}

interface Rocket {
  x: number
  fromY: number
  toY: number
  age: number
  flight: number
  color: string
  cue: Cue
}

/** More than this many sparks and new ones are left out: a phone has to keep up. */
const MAX_SPARKS = 900

/** A line without any length is not drawn at all, not even its round ends. */
const DOT = 0.01

const easeOut = (t: number) => 1 - (1 - t) ** 3

/**
 * Fireworks over a sky of a given size: rockets that climb and burst, and digits made of sparks.
 * It knows no clock and no page. Whoever runs it calls `step` with the time that passed, `draw`
 * with a canvas, and stops once it is `idle`.
 */
export class FireworksSimulation {
  private readonly sparks: Spark[] = []
  private readonly rockets: Rocket[] = []
  private cues: Cue[] = []
  private time = 0
  private width = 0
  private height = 0

  /**
   * `colors` are what the bursts pick from; the first also draws the rockets, the willows and the
   * digits. `random` answers as Math.random does.
   */
  constructor(
    private colors: readonly string[],
    private readonly random: () => number = Math.random,
  ) {}

  /** Nothing in the sky and nothing to come. */
  get idle(): boolean {
    return this.sparks.length === 0 && this.rockets.length === 0 && this.cues.length === 0
  }

  get sparkCount(): number {
    return this.sparks.length
  }

  resize(width: number, height: number): void {
    this.width = width
    this.height = height
  }

  recolor(colors: readonly string[]): void {
    this.colors = colors
  }

  /** Adds a show to whatever is still going on. */
  play(cues: readonly Cue[]): void {
    this.cues.push(...cues.map((cue) => ({ ...cue, at: this.time + cue.at })))
  }

  /** An empty sky at once. */
  clear(): void {
    this.sparks.length = 0
    this.rockets.length = 0
    this.cues = []
  }

  step(seconds: number): void {
    this.time += seconds
    const due = this.cues.filter((cue) => cue.at <= this.time)
    if (due.length > 0) {
      this.cues = this.cues.filter((cue) => cue.at > this.time)
      for (const cue of due) this.launch(cue)
    }
    this.moveRockets(seconds)
    this.moveSparks(seconds)
  }

  /** `additive` lets crossing sparks add up to white, which only shows on a dark page. */
  draw(canvas: CanvasRenderingContext2D, additive: boolean): void {
    canvas.clearRect(0, 0, this.width, this.height)
    canvas.lineCap = 'round'
    canvas.globalCompositeOperation = additive ? 'lighter' : 'source-over'
    for (const spark of this.sparks) {
      canvas.globalAlpha = this.brightness(spark)
      canvas.strokeStyle = spark.color
      canvas.lineWidth = spark.size
      canvas.beginPath()
      canvas.moveTo(spark.x - spark.vx * spark.tail, spark.y - spark.vy * spark.tail - DOT)
      canvas.lineTo(spark.x, spark.y)
      canvas.stroke()
    }
    canvas.globalAlpha = 1
  }

  private get accent(): string {
    return this.colors[0] ?? '#ffffff'
  }

  /** The side every size follows, so a burst suits a phone as it does a wide screen. */
  private get unit(): number {
    return Math.min(this.width, this.height)
  }

  private between(low: number, high: number): number {
    return low + this.random() * (high - low)
  }

  private pick<T>(from: readonly T[]): T {
    return from[Math.floor(this.random() * from.length)]!
  }

  /** Digits appear where they are due; anything else climbs there first. */
  private launch(cue: Cue): void {
    if (cue.text) {
      this.spell(
        cue.text,
        (cue.x ?? 0.5) * this.width,
        (cue.y ?? 0.35) * this.height,
        cue.lasts ?? 3,
      )
      return
    }
    this.rockets.push({
      x: (cue.x ?? this.between(0.12, 0.88)) * this.width,
      fromY: this.height,
      toY: (cue.y ?? this.between(0.12, 0.45)) * this.height,
      age: 0,
      flight: this.between(0.9, 1.3),
      color: this.pick(this.colors) ?? this.accent,
      cue,
    })
  }

  private moveRockets(seconds: number): void {
    for (let i = this.rockets.length - 1; i >= 0; i--) {
      const rocket = this.rockets[i]!
      rocket.age += seconds
      const y =
        rocket.fromY +
        (rocket.toY - rocket.fromY) * easeOut(Math.min(1, rocket.age / rocket.flight))
      if (rocket.age >= rocket.flight) {
        this.rockets.splice(i, 1)
        this.explode(rocket.cue.burst ?? this.pick(BURSTS), rocket.x, rocket.toY, rocket.color)
      } else {
        this.add({
          x: rocket.x + this.between(-1, 1),
          y,
          vx: this.between(-8, 8),
          vy: this.between(20, 60),
          life: this.between(0.25, 0.5),
          size: 2.4,
          color: this.accent,
          drag: 1,
          gravity: 0,
          tail: 0.08,
        })
      }
    }
  }

  private explode(burst: Burst, x: number, y: number, color: string): void {
    const willow = burst === 'willow'
    const count = burst === 'ring' ? 48 : 110
    const radius = this.unit * this.between(0.16, 0.27)
    const drag = willow ? 1.5 : 2.4
    const second = this.pick(this.colors) ?? color
    for (let i = 0; i < count; i++) {
      const angle = (i / count) * Math.PI * 2 + this.between(-0.05, 0.05)
      // A ball seen from the side: spread evenly over its disc. A ring keeps to its edge.
      const reach = burst === 'ring' ? 1 : Math.sqrt(this.between(0.04, 1))
      const speed = radius * reach * drag
      this.add({
        x,
        y,
        vx: Math.cos(angle) * speed,
        vy: Math.sin(angle) * speed * (burst === 'ring' ? 0.45 : 1),
        life: willow ? this.between(2, 2.8) : this.between(1.1, 1.8),
        size: willow ? 2 : 2.8,
        color: willow ? this.accent : reach < 0.55 ? second : color,
        drag,
        gravity: this.unit * (willow ? 0.12 : 0.07),
        tail: willow ? 0.18 : 0.08,
        twinkles: burst === 'crackle',
      })
    }
  }

  private spell(text: string, x: number, y: number, seconds: number): void {
    const { dots, columns, rows } = dotsOf(text)
    const gap = Math.min((this.width * 0.8) / columns, (this.height * 0.34) / rows)
    for (const [column, row] of dots) {
      this.add({
        x,
        y,
        life: seconds * this.between(0.88, 1.06),
        size: Math.max(1.5, gap * this.between(0.32, 0.46)),
        color: this.accent,
        drag: 1,
        gravity: this.unit * 0.1,
        tail: 0.04,
        twinkles: true,
        home: {
          fromX: x,
          fromY: y,
          // A little off its place, so it looks like sparks and not like a print.
          x: x + (column - (columns - 1) / 2 + this.between(-0.12, 0.12)) * gap,
          y: y + (row - (rows - 1) / 2 + this.between(-0.12, 0.12)) * gap,
        },
      })
    }
  }

  private add(
    spark: Omit<Spark, 'age' | 'vx' | 'vy' | 'twinkles'> &
      Partial<Pick<Spark, 'vx' | 'vy' | 'twinkles'>>,
  ): void {
    if (this.sparks.length >= MAX_SPARKS) return
    this.sparks.push({ vx: 0, vy: 0, twinkles: false, ...spark, age: 0 })
  }

  private moveSparks(seconds: number): void {
    for (const spark of this.sparks) {
      spark.age += seconds
      const { home } = spark
      if (home && spark.age < spark.life * 0.7) {
        const way = easeOut(Math.min(1, spark.age / Math.min(0.6, spark.life * 0.3)))
        spark.x = home.fromX + (home.x - home.fromX) * way
        spark.y = home.fromY + (home.y - home.fromY) * way
        continue
      }
      const slowed = Math.exp(-spark.drag * seconds)
      spark.vx *= slowed
      spark.vy = spark.vy * slowed + spark.gravity * seconds
      spark.x += spark.vx * seconds
      spark.y += spark.vy * seconds
    }
    let kept = 0
    for (const spark of this.sparks) if (spark.age < spark.life) this.sparks[kept++] = spark
    this.sparks.length = kept
  }

  /** Full at first, then fading out: digits only as they fall, so they can be read until then. */
  private brightness(spark: Spark): number {
    const left = 1 - spark.age / spark.life
    const fade = Math.max(0, Math.min(1, left / (spark.home ? 0.3 : 0.6)))
    return spark.twinkles && fade < 1 ? fade * this.between(0.35, 1) : fade
  }
}
