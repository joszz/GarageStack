// Puts still WebP pictures together into one animated WebP, so the screenshot script needs no
// image library: the browser encodes each frame (scripts/screenshots.mjs) and this only lays the
// frames out in the container the format describes
// (https://developers.google.com/speed/webp/docs/riff_container#animation).

/**
 * One frame of the animation: a still WebP of part of the picture, and where that part goes. Each
 * frame is drawn over the one before it, so after the first a frame need only hold what changed.
 *
 * @typedef {object} Frame
 * @property {Buffer} webp A still WebP, as a canvas encodes it.
 * @property {number} x Where its left edge goes; even, as the format stores half of it.
 * @property {number} y Where its top edge goes; even, as the format stores half of it.
 */

/**
 * The animated WebP of the frames, each shown `frameMs` long, looping for ever.
 *
 * @param {Frame[]} frames
 * @param {{ width: number, height: number, frameMs: number }} options The whole picture's size.
 * @returns {Buffer}
 */
export function animatedWebp(frames, { width, height, frameMs }) {
  if (frames.length === 0) throw new Error('animatedWebp: an animation needs a frame')
  let alpha = false
  const anmf = frames.map(({ webp, x, y }) => {
    if (x % 2 !== 0 || y % 2 !== 0)
      throw new Error(`animatedWebp: a frame at ${x},${y} is not on even pixels`)
    const { chunks, frameWidth, frameHeight } = readStill(webp)
    alpha ||= chunks.some((chunk) => chunk.toString('ascii', 0, 4) === 'ALPH')
    const header = Buffer.alloc(16)
    header.writeUIntLE(x / 2, 0, 3)
    header.writeUIntLE(y / 2, 3, 3)
    header.writeUIntLE(frameWidth - 1, 6, 3)
    header.writeUIntLE(frameHeight - 1, 9, 3)
    header.writeUIntLE(frameMs, 12, 3)
    // Not blended with what lies under it (bit 1), and left in place for the next frame (bit 0 off).
    header.writeUInt8(0b10, 15)
    return chunk('ANMF', Buffer.concat([header, ...chunks]))
  })

  const vp8x = Buffer.alloc(10)
  // Animation (bit 1), and alpha (bit 4) when a frame has it.
  vp8x.writeUInt8(0b10 | (alpha ? 0b10000 : 0), 0)
  vp8x.writeUIntLE(width - 1, 4, 3)
  vp8x.writeUIntLE(height - 1, 7, 3)
  // A background of opaque black, and 0 loops: for ever.
  const anim = Buffer.from([0, 0, 0, 255, 0, 0])

  const body = Buffer.concat([
    Buffer.from('WEBP'),
    chunk('VP8X', vp8x),
    chunk('ANIM', anim),
    ...anmf,
  ])
  const riff = Buffer.alloc(8)
  riff.write('RIFF', 0, 'ascii')
  riff.writeUInt32LE(body.length, 4)
  return Buffer.concat([riff, body])
}

// A chunk: its four-letter name, its size, its data, and a byte of padding after an odd size.
function chunk(name, data) {
  const header = Buffer.alloc(8)
  header.write(name, 0, 'ascii')
  header.writeUInt32LE(data.length, 4)
  return Buffer.concat([header, data, Buffer.alloc(data.length % 2)])
}

// The chunks of a still WebP that hold its picture (its alpha, then its image), with its size. A
// VP8X chunk in front, which an encoder writes for a picture with alpha, gives the size; without
// one the image chunk's own header does.
function readStill(webp) {
  if (webp.toString('ascii', 0, 4) !== 'RIFF' || webp.toString('ascii', 8, 12) !== 'WEBP') {
    throw new Error('animatedWebp: a frame is not a WebP')
  }
  const chunks = []
  let size = null
  for (let offset = 12; offset + 8 <= webp.length;) {
    const name = webp.toString('ascii', offset, offset + 4)
    const length = webp.readUInt32LE(offset + 4)
    const end = offset + 8 + length + (length % 2)
    const data = webp.subarray(offset + 8, offset + 8 + length)
    if (name === 'VP8X') {
      size = { frameWidth: data.readUIntLE(4, 3) + 1, frameHeight: data.readUIntLE(7, 3) + 1 }
    } else if (name === 'ALPH' || name === 'VP8 ' || name === 'VP8L') {
      chunks.push(webp.subarray(offset, end))
      if (name !== 'ALPH') size ??= imageSize(name, data)
    }
    offset = end
  }
  if (!size || !chunks.some((part) => part.toString('ascii', 0, 4) !== 'ALPH')) {
    throw new Error('animatedWebp: a frame holds no picture')
  }
  return { chunks, ...size }
}

// The size a lossy (VP8) or lossless (VP8L) image chunk gives in its own header.
function imageSize(name, data) {
  if (name === 'VP8 ') {
    // A frame tag of 3 bytes and the start code 9d 01 2a, then 14 bits each of width and height.
    return {
      frameWidth: data.readUInt16LE(6) & 0x3fff,
      frameHeight: data.readUInt16LE(8) & 0x3fff,
    }
  }
  // The signature byte 0x2f, then 14 bits each of width - 1 and height - 1.
  const bits = data.readUInt32LE(1)
  return { frameWidth: (bits & 0x3fff) + 1, frameHeight: ((bits >> 14) & 0x3fff) + 1 }
}
