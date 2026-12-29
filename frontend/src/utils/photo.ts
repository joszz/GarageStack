// The longest side a photo is kept at: sharp on a phone's whole width, and a few hundred kB.
const LONGEST_SIDE = 1400
const QUALITIES = [0.82, 0.7, 0.55] as const

/**
 * A photo made small enough to keep, as a JPEG. Drawing it anew also leaves out everything the
 * camera wrote into the file, where it was taken included. Null when this browser cannot read the
 * file as a picture, or cannot make it small enough.
 */
export async function shrinkPhoto(file: Blob, maxBytes: number): Promise<Blob | null> {
  let picture: ImageBitmap
  try {
    // Turned the way the camera was held, which the drawing would otherwise lose.
    picture = await createImageBitmap(file, { imageOrientation: 'from-image' })
  } catch {
    return null
  }
  const scale = Math.min(1, LONGEST_SIDE / Math.max(picture.width, picture.height))
  const canvas = document.createElement('canvas')
  canvas.width = Math.max(1, Math.round(picture.width * scale))
  canvas.height = Math.max(1, Math.round(picture.height * scale))
  canvas.getContext('2d')?.drawImage(picture, 0, 0, canvas.width, canvas.height)
  picture.close()

  for (const quality of QUALITIES) {
    const small = await new Promise<Blob | null>((resolve) =>
      canvas.toBlob(resolve, 'image/jpeg', quality),
    )
    if (small && small.type === 'image/jpeg' && small.size <= maxBytes) return small
  }
  return null
}
