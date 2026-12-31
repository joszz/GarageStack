import { afterEach, describe, expect, it, vi } from 'vitest'
import { fetchAddedThemes } from '../themesApi'

const sepia = {
  id: 'sepia',
  name: 'Sepia',
  author: 'Someone',
  base: 'light',
  tokens: { '--color-bg': '#f4ecd8' },
}

/** nginx, with these files in its folder. */
function serve(files: Record<string, string>, extra: object[] = []) {
  const json = (body: string) =>
    new Response(body, { headers: { 'Content-Type': 'application/json' } })
  vi.stubGlobal('fetch', async (url: string) => {
    if (url === '/themes/')
      return json(
        JSON.stringify([
          ...Object.entries(files).map(([name, body]) => ({
            name,
            type: 'file',
            size: body.length,
          })),
          ...extra,
        ]),
      )
    const file = files[decodeURIComponent(url.replace('/themes/', ''))]
    return file === undefined ? new Response('', { status: 404 }) : json(file)
  })
}

describe('fetchAddedThemes', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    vi.restoreAllMocks()
  })

  it('reads every theme file in the folder, and nothing else', async () => {
    serve({ 'sepia.json': JSON.stringify(sepia), 'my note.txt': 'x' }, [
      { name: 'old', type: 'directory' },
      { name: 'huge.json', type: 'file', size: 10_000_000 },
    ])

    expect(await fetchAddedThemes()).toEqual([sepia])
  })

  it('says what is wrong with a file, and keeps the others', async () => {
    const warn = vi.spyOn(console, 'warn').mockImplementation(() => {})
    serve({ 'broken.json': '{ "id": ', 'sepia.json': JSON.stringify(sepia) })

    expect(await fetchAddedThemes()).toEqual([sepia])
    expect(warn).toHaveBeenCalledExactlyOnceWith(expect.stringContaining('broken.json'))
  })

  it.each([
    ['there is no folder', new Response('', { status: 404 })],
    [
      'a development server answers with its page',
      new Response('<!doctype html>', { headers: { 'Content-Type': 'text/html' } }),
    ],
  ])('finds none where %s', async (_, response) => {
    vi.stubGlobal('fetch', async () => response)
    expect(await fetchAddedThemes()).toEqual([])
  })
})
