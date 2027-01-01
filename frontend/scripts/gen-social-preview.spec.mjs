import { readFile } from 'node:fs/promises'
import { join } from 'node:path'
import { describe, it, expect } from 'vitest'

const FILE = join(import.meta.dirname, '..', '..', '.github', 'social-preview.png')

describe('the social preview', () => {
  it('is a PNG of the size and weight GitHub takes', async () => {
    const png = await readFile(FILE)
    expect(png.subarray(1, 4).toString('ascii')).toBe('PNG')
    expect({ width: png.readUInt32BE(16), height: png.readUInt32BE(20) }).toEqual({
      width: 1280,
      height: 640,
    })
    expect(png.length).toBeLessThan(1_000_000)
  })
})
