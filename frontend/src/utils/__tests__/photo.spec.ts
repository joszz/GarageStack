import { afterEach, describe, expect, it, vi } from 'vitest'
import { shrinkPhoto } from '../photo'

function stubBrowser(width: number, height: number, sizes: number[]) {
  const close = vi.fn<() => void>()
  vi.stubGlobal(
    'createImageBitmap',
    vi.fn<() => Promise<unknown>>().mockResolvedValue({ width, height, close }),
  )
  const drawn: [number, number][] = []
  vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockReturnValue({
    drawImage: (_: unknown, __: number, ___: number, w: number, h: number) => drawn.push([w, h]),
  } as unknown as null)
  vi.spyOn(HTMLCanvasElement.prototype, 'toBlob').mockImplementation((done) => {
    done(new Blob([new Uint8Array(sizes.shift() ?? 1)], { type: 'image/jpeg' }))
  })
  return { drawn, close }
}

afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

describe('shrinkPhoto', () => {
  it('brings a big photo down to size, and lets go of it', async () => {
    const { drawn, close } = stubBrowser(5600, 4200, [500])
    const photo = await shrinkPhoto(new Blob(['x']), 1000)
    expect(photo?.size).toBe(500)
    expect(drawn).toEqual([[1400, 1050]])
    expect(close).toHaveBeenCalled()
  })

  it('leaves a small one its size', async () => {
    const { drawn } = stubBrowser(300, 200, [10])
    await shrinkPhoto(new Blob(['x']), 1000)
    expect(drawn).toEqual([[300, 200]])
  })

  it('tries a lower quality until it fits, and gives up when none does', async () => {
    stubBrowser(100, 100, [3000, 900])
    expect((await shrinkPhoto(new Blob(['x']), 1000))?.size).toBe(900)
    stubBrowser(100, 100, [3000, 2000, 1500])
    expect(await shrinkPhoto(new Blob(['x']), 1000)).toBeNull()
  })

  it('answers nothing for a file that is no picture', async () => {
    vi.stubGlobal(
      'createImageBitmap',
      vi.fn<() => Promise<unknown>>().mockRejectedValue(new Error('no picture')),
    )
    expect(await shrinkPhoto(new Blob(['text']), 1000)).toBeNull()
  })
})
