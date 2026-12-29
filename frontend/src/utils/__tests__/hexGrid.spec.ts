import { describe, expect, it } from 'vitest'
import {
  cellCentre,
  cellCorners,
  cellFactor,
  cellOf,
  hexSide,
  outlineOf,
  parentCell,
} from '../hexGrid'

describe('hexGrid', () => {
  // The same positions as HexGridTests.cs: the server counts the cells this draws.
  it.each([
    [50, [52.3676, 4.9041], { q: -2045, r: 4743 }],
    [-20, [-23.22, -44.715], { q: -3010, r: -2685 }],
  ] as const)('names a cell as the server does, on the grid for %i°', (grid, position, cell) => {
    expect(cellOf([...position], hexSide(grid))).toEqual(cell)
  })

  it('puts the middle and the corners of a cell round the position it was found by', () => {
    const side = hexSide(50)
    const cell = cellOf([52.3676, 4.9041], side)
    const [latitude, longitude] = cellCentre(cell, side)
    expect(cellOf([latitude, longitude], side)).toEqual(cell)

    const corners = cellCorners(cell, side)
    expect(corners).toHaveLength(6)
    expect(corners[0]![1]).toBeCloseTo(longitude, 9)
    expect(corners[0]![0]).toBeGreaterThan(latitude)
  })

  it('runs the outline round a group of cells, not through it', () => {
    const side = hexSide(50)
    expect(outlineOf([{ q: 0, r: 0 }], side)).toHaveLength(6)
    // Two cells share one edge, which neither shows.
    expect(
      outlineOf(
        [
          { q: 0, r: 0 },
          { q: 1, r: 0 },
        ],
        side,
      ),
    ).toHaveLength(10)
    // Seven in a ring round the middle one: only their outer edges.
    const flower = [
      [0, 0],
      [1, 0],
      [0, 1],
      [-1, 1],
      [-1, 0],
      [0, -1],
      [1, -1],
    ].map(([q, r]) => ({ q: q!, r: r! }))
    expect(outlineOf(flower, side)).toHaveLength(18)
  })

  it('draws bigger cells on a map zoomed out, and the cells themselves close by', () => {
    const side = hexSide(50)
    expect(cellFactor(13, side)).toBe(1)
    const far = cellFactor(6, side)
    expect(far).toBeGreaterThan(8)
    expect(parentCell({ q: 5, r: 5 }, side, 1)).toEqual({ q: 5, r: 5 })
    expect(parentCell({ q: 1, r: 0 }, side, far)).toEqual(parentCell({ q: 0, r: 1 }, side, far))
  })
})
