import { describe, it, expect } from 'vitest'
import { webpSize } from './webpSize.mjs'

/** The start of a WebP: the container's header, then its first chunk. */
function webp(name, data) {
  const header = Buffer.alloc(20)
  header.write('RIFF', 0, 'ascii')
  header.write('WEBP', 8, 'ascii')
  header.write(name, 12, 'ascii')
  header.writeUInt32LE(data.length, 16)
  return Buffer.concat([header, data])
}

describe('webpSize', () => {
  it('reads the size of an extended WebP, animated or with alpha', () => {
    const data = Buffer.alloc(10)
    data.writeUIntLE(1279, 4, 3)
    data.writeUIntLE(799, 7, 3)
    expect(webpSize(webp('VP8X', data))).toEqual({ width: 1280, height: 800 })
  })

  it('reads the size of a lossy WebP', () => {
    const data = Buffer.alloc(10)
    data.writeUInt16LE(780, 6)
    data.writeUInt16LE(1688, 8)
    expect(webpSize(webp('VP8 ', data))).toEqual({ width: 780, height: 1688 })
  })

  it('reads the size of a lossless WebP', () => {
    const data = Buffer.alloc(5)
    data.writeUInt32LE(639 | (399 << 14), 1)
    expect(webpSize(webp('VP8L', data))).toEqual({ width: 640, height: 400 })
  })

  it('refuses anything else', () => {
    expect(() => webpSize(Buffer.from('a PNG, by the look of it'))).toThrow('not a WebP')
    expect(() => webpSize(webp('EXIF', Buffer.alloc(10)))).toThrow('holds no picture')
  })
})
