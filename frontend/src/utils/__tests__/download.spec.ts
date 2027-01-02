import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { downloadCsv, downloadGpx } from '../download'

describe('downloads', () => {
  let saved: { name: string; href: string; inPage: boolean } | null
  let blob: Blob | null
  const revoke = vi.fn<(url: string) => void>()

  beforeEach(() => {
    saved = null
    blob = null
    revoke.mockReset()
    vi.useFakeTimers()
    vi.stubGlobal(
      'URL',
      Object.assign(class extends URL {}, {
        createObjectURL: (given: Blob) => {
          blob = given
          return 'blob:file'
        },
        revokeObjectURL: revoke,
      }),
    )
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (
      this: HTMLAnchorElement,
    ) {
      saved = { name: this.download, href: this.getAttribute('href')!, inPage: this.isConnected }
    })
  })
  afterEach(() => {
    vi.restoreAllMocks()
    vi.unstubAllGlobals()
    vi.useRealTimers()
  })

  const bytes = () =>
    new Promise<number[]>((resolve) => {
      vi.useRealTimers()
      const reader = new FileReader()
      reader.onload = () => resolve(Array.from(new Uint8Array(reader.result as ArrayBuffer)))
      reader.readAsArrayBuffer(blob!)
    })

  it('saves a CSV with the mark Excel needs to read its accents', async () => {
    downloadCsv('trips.csv', 'Café')

    // Some browsers only follow a link that is in the page.
    expect(saved).toEqual({ name: 'trips.csv', href: 'blob:file', inPage: true })
    expect(blob!.type).toBe('text/csv;charset=utf-8')
    expect((await bytes()).slice(0, 3)).toEqual([0xef, 0xbb, 0xbf])
  })

  it('saves a GPX track, and lets go of it only once the download has started', () => {
    downloadGpx('trip.gpx', '<gpx/>')

    expect(saved?.name).toBe('trip.gpx')
    expect(blob!.type).toBe('application/gpx+xml')
    expect(document.querySelector('a[download]')).toBeNull()
    expect(revoke).not.toHaveBeenCalled()
    vi.runAllTimers()
    expect(revoke).toHaveBeenCalledWith('blob:file')
  })
})
