/** A colour by its channels, 0 to 255, with its opacity from 0 to 1. */
export interface Rgba {
  r: number
  g: number
  b: number
  a: number
}

/** The colour notations a stylesheet or a MapLibre style may use: hex, rgb(a) and hsl(a). */
export function parseColor(value: string): Rgba | null {
  const input = value.trim().toLowerCase()

  const hex = /^#([\da-f]{3,8})$/.exec(input)
  if (hex) {
    const digits = hex[1]!
    const short = digits.length <= 4
    const size = short ? 1 : 2
    const part = (index: number) => {
      const slice = digits.slice(index * size, index * size + size)
      if (slice.length < size) return null
      const parsed = Number.parseInt(short ? slice + slice : slice, 16)
      return Number.isNaN(parsed) ? null : parsed
    }
    const [r, g, b] = [part(0), part(1), part(2)]
    if (r === null || g === null || b === null) return null
    const alpha = part(3)
    return { r, g, b, a: alpha === null ? 1 : alpha / 255 }
  }

  const parts = /^(rgba?|hsla?)\(([^)]+)\)$/.exec(input)
  if (!parts) return null
  const numbers = parts[2]!
    .split(/[\s,/]+/)
    .filter(Boolean)
    .map((token) => Number.parseFloat(token))
  if (numbers.some(Number.isNaN) || numbers.length < 3) return null
  const alpha = numbers.length > 3 ? clamp(numbers[3]!, 0, 1) : 1

  if (parts[1]!.startsWith('rgb')) {
    return { r: numbers[0]!, g: numbers[1]!, b: numbers[2]!, a: alpha }
  }
  return { ...hslToRgb(numbers[0]!, numbers[1]! / 100, numbers[2]! / 100), a: alpha }
}

function hslToRgb(hue: number, saturation: number, lightness: number): Omit<Rgba, 'a'> {
  const c = (1 - Math.abs(2 * lightness - 1)) * saturation
  const h = (((hue % 360) + 360) % 360) / 60
  const x = c * (1 - Math.abs((h % 2) - 1))
  const [r, g, b] = (
    [
      [c, x, 0],
      [x, c, 0],
      [0, c, x],
      [0, x, c],
      [x, 0, c],
      [c, 0, x],
    ] as const
  )[Math.floor(h) % 6]!
  const m = lightness - c / 2
  return {
    r: Math.round((r + m) * 255),
    g: Math.round((g + m) * 255),
    b: Math.round((b + m) * 255),
  }
}

function clamp(value: number, min: number, max: number): number {
  return Math.min(max, Math.max(min, value))
}

/** WCAG's relative luminance: 0 for black, 1 for white. */
export function luminance({ r, g, b }: Rgba): number {
  const channel = (value: number) => {
    const c = value / 255
    return c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4
  }
  return 0.2126 * channel(r) + 0.7152 * channel(g) + 0.0722 * channel(b)
}

/** WCAG's contrast ratio, 1 to 21, of a possibly translucent colour on the opaque one under it. */
export function contrastOn(color: Rgba, background: Rgba): number {
  const blend = (over: number, under: number) => color.a * over + (1 - color.a) * under
  const shown = luminance({
    r: blend(color.r, background.r),
    g: blend(color.g, background.g),
    b: blend(color.b, background.b),
    a: 1,
  })
  const under = luminance(background)
  return (Math.max(shown, under) + 0.05) / (Math.min(shown, under) + 0.05)
}

/** The colour at an opacity, for a canvas; a value that is no colour comes back as it is. */
export function withAlpha(value: string, alpha: number): string {
  const color = parseColor(value)
  return color ? `rgba(${color.r},${color.g},${color.b},${alpha})` : value
}
