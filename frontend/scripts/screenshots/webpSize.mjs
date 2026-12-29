/**
 * The size of a WebP picture, still or animated. Its first chunk holds it: VP8X where there is
 * one, or else the image itself, lossy (VP8) or lossless (VP8L).
 *
 * @param {Buffer} webp
 * @returns {{ width: number, height: number }}
 */
export function webpSize(webp) {
  if (webp.toString('ascii', 0, 4) !== 'RIFF' || webp.toString('ascii', 8, 12) !== 'WEBP') {
    throw new Error('webpSize: not a WebP')
  }
  const name = webp.toString('ascii', 12, 16)
  const data = webp.subarray(20)
  if (name === 'VP8X') {
    return { width: data.readUIntLE(4, 3) + 1, height: data.readUIntLE(7, 3) + 1 }
  }
  if (name === 'VP8 ') {
    // A frame tag of 3 bytes and the start code 9d 01 2a, then 14 bits each of width and height.
    return { width: data.readUInt16LE(6) & 0x3fff, height: data.readUInt16LE(8) & 0x3fff }
  }
  if (name === 'VP8L') {
    // The signature byte 0x2f, then 14 bits each of width - 1 and height - 1.
    const bits = data.readUInt32LE(1)
    return { width: (bits & 0x3fff) + 1, height: ((bits >> 14) & 0x3fff) + 1 }
  }
  throw new Error('webpSize: the WebP holds no picture')
}
