import { describe, it, expect } from 'vitest'
import { animatedWebp } from './animatedWebp.mjs'

// A still WebP as a lossless encoder writes it: one VP8L chunk whose header carries the size. The
// pixels after the header are made up, since the container never reads them.
function lossless(width, height, pixels = 3) {
  const data = Buffer.alloc(5 + pixels)
  data.writeUInt8(0x2f, 0)
  data.writeUInt32LE((width - 1) | ((height - 1) << 14), 1)
  return still([['VP8L', data]])
}

// A still WebP as a lossy encoder writes it for a picture with alpha: VP8X with the size, ALPH, VP8.
function lossyWithAlpha(width, height) {
  const vp8x = Buffer.alloc(10)
  vp8x.writeUInt8(0b10000, 0)
  vp8x.writeUIntLE(width - 1, 4, 3)
  vp8x.writeUIntLE(height - 1, 7, 3)
  return still([
    ['VP8X', vp8x],
    ['ALPH', Buffer.from([1, 2, 3])],
    ['VP8 ', Buffer.alloc(10)],
  ])
}

function still(chunks) {
  const body = Buffer.concat([
    Buffer.from('WEBP'),
    ...chunks.map(([name, data]) => {
      const header = Buffer.alloc(8)
      header.write(name, 0, 'ascii')
      header.writeUInt32LE(data.length, 4)
      return Buffer.concat([header, data, Buffer.alloc(data.length % 2)])
    }),
  ])
  const riff = Buffer.alloc(8)
  riff.write('RIFF', 0, 'ascii')
  riff.writeUInt32LE(body.length, 4)
  return Buffer.concat([riff, body])
}

// The chunks at the top level of a WebP, by name, with their data.
function chunksOf(webp) {
  const found = []
  for (let offset = 12; offset < webp.length;) {
    const length = webp.readUInt32LE(offset + 4)
    found.push({
      name: webp.toString('ascii', offset, offset + 4),
      data: webp.subarray(offset + 8, offset + 8 + length),
    })
    offset += 8 + length + (length % 2)
  }
  return found
}

describe('animatedWebp', () => {
  it('lays the frames out as an animation of the whole picture, looping for ever', () => {
    const webp = animatedWebp(
      [
        { webp: lossless(1280, 800), x: 0, y: 0 },
        { webp: lossless(300, 120), x: 40, y: 6 },
      ],
      { width: 1280, height: 800, frameMs: 125 },
    )

    expect(webp.toString('ascii', 0, 4)).toBe('RIFF')
    expect(webp.readUInt32LE(4)).toBe(webp.length - 8)
    expect(webp.toString('ascii', 8, 12)).toBe('WEBP')
    const [vp8x, anim, ...frames] = chunksOf(webp)
    expect(vp8x.name).toBe('VP8X')
    expect(vp8x.data.readUInt8(0)).toBe(0b10)
    expect([vp8x.data.readUIntLE(4, 3), vp8x.data.readUIntLE(7, 3)]).toEqual([1279, 799])
    expect(anim.name).toBe('ANIM')
    expect(anim.data.readUInt16LE(4)).toBe(0)
    expect(frames.map((frame) => frame.name)).toEqual(['ANMF', 'ANMF'])
  })

  it('places each frame where it goes, for as long as a frame lasts, over the one before', () => {
    const webp = animatedWebp(
      [
        { webp: lossless(1280, 800), x: 0, y: 0 },
        { webp: lossless(300, 120), x: 40, y: 6 },
      ],
      { width: 1280, height: 800, frameMs: 125 },
    )

    const second = chunksOf(webp)[3].data
    expect([second.readUIntLE(0, 3), second.readUIntLE(3, 3)]).toEqual([20, 3])
    expect([second.readUIntLE(6, 3), second.readUIntLE(9, 3)]).toEqual([299, 119])
    expect(second.readUIntLE(12, 3)).toBe(125)
    expect(second.readUInt8(15)).toBe(0b10)
    // The frame's own picture follows, padded to an even length.
    expect(second.toString('ascii', 16, 20)).toBe('VP8L')
    expect(second.readUInt32LE(20)).toBe(8)
  })

  it('keeps the alpha of a frame with its picture, and says the animation has alpha', () => {
    const webp = animatedWebp([{ webp: lossyWithAlpha(64, 32), x: 0, y: 0 }], {
      width: 64,
      height: 32,
      frameMs: 100,
    })

    const [vp8x, , frame] = chunksOf(webp)
    expect(vp8x.data.readUInt8(0)).toBe(0b10010)
    expect([frame.data.readUIntLE(6, 3), frame.data.readUIntLE(9, 3)]).toEqual([63, 31])
    expect(frame.data.toString('ascii', 16, 20)).toBe('ALPH')
    expect(frame.data.toString('ascii', 28, 32)).toBe('VP8 ')
  })

  it('reads the size of a lossy frame from its own header', () => {
    const data = Buffer.alloc(10)
    data.writeUInt16LE(640, 6)
    data.writeUInt16LE(400, 8)
    const webp = animatedWebp([{ webp: still([['VP8 ', data]]), x: 0, y: 0 }], {
      width: 640,
      height: 400,
      frameMs: 100,
    })

    const frame = chunksOf(webp)[2].data
    expect([frame.readUIntLE(6, 3), frame.readUIntLE(9, 3)]).toEqual([639, 399])
  })

  it('refuses a frame on an odd pixel, a frame that is no WebP, and no frames at all', () => {
    const options = { width: 10, height: 10, frameMs: 100 }

    expect(() => animatedWebp([{ webp: lossless(2, 2), x: 1, y: 0 }], options)).toThrow(/even/)
    expect(() =>
      animatedWebp([{ webp: Buffer.from('not a picture'), x: 0, y: 0 }], options),
    ).toThrow(/not a WebP/)
    expect(() => animatedWebp([], options)).toThrow(/needs a frame/)
  })
})
