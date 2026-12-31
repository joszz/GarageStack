// The digits as a sign of lamps shows them: five wide and seven high, one string per digit with
// its rows after each other.
const WIDTH = 5
const HEIGHT = 7
const DIGITS = [
  '.###.#...##...##...##...##...#.###.',
  '..#...##....#....#....#....#...###.',
  '.###.#...#....#...#...#...#...#####',
  '.###.#...#....#..##.....##...#.###.',
  '...#...##..#.#.#..#.#####...#....#.',
  '######....####.....#....##...#.###.',
  '..##..#...#....####.#...##...#.###.',
  '#####....#...#...#...#....#....#...',
  '.###.#...##...#.###.#...##...#.###.',
  '.###.#...##...#.####....#...#..##..',
]

export interface Dots {
  /** The lit dots, as column and row. */
  dots: [column: number, row: number][]
  columns: number
  rows: number
}

/** Sparks per lamp, across and down: enough for a line of them to read as a stroke. */
const PER_LAMP = 2

/** The dots that spell a number, with a gap of one lamp between its digits. */
export function dotsOf(number: string): Dots {
  const digits = [...number].filter((digit) => digit >= '0' && digit <= '9')
  const dots = digits.flatMap((digit, place) =>
    [...DIGITS[Number(digit)]!].flatMap((lamp, i): [number, number][] =>
      lamp === '#' ? lampAt(place * (WIDTH + 1) + (i % WIDTH), Math.floor(i / WIDTH)) : [],
    ),
  )
  return {
    dots,
    columns: Math.max(1, digits.length * (WIDTH + 1) - 1) * PER_LAMP,
    rows: HEIGHT * PER_LAMP,
  }
}

function lampAt(column: number, row: number): [number, number][] {
  return Array.from({ length: PER_LAMP ** 2 }, (_, i) => [
    column * PER_LAMP + (i % PER_LAMP),
    row * PER_LAMP + Math.floor(i / PER_LAMP),
  ])
}
