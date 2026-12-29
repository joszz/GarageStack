import { describe, it, expect } from 'vitest'
import { INDEX, buildGuides, pageName, readIndex } from './guides.mjs'

const TEMPLATE = `<title>{{title}}</title><meta content="{{description}}" /><link href="{{url}}" />
<link href="assets/docs.css" /><a href="./">Home</a><a href="docs/">Docs</a><a href="#main">Skip</a>
<nav>{{menu}}</nav><aside>{{contents}}</aside><main>{{body}}</main><a href="{{source}}">Source</a>`

const FILES = {
  [INDEX]: `# Documentation

## Using it

| Guide | What is in it |
| --- | --- |
| [Map](features/MAP.md) | Trips & \`layers\` |
| [Screenshots](screenshots/README.md) | Every page |

## Working on it

| Guide | What is in it |
| --- | --- |
| [One container](../docker/all-in-one/README.md) and [security](../.github/SECURITY.md) | The rest, also on [the site](https://example.org) |
`,
  'documentation/features/MAP.md':
    '# The map\n\n## Layers\n\n### Fuel & more\n\n![A trip](../screenshots/desktop-map.webp)\n\n' +
    '[up](#layers) [container](../../docker/all-in-one/README.md#ports) [index](../README.md) ' +
    '[code](../../src/Map.cs) [folder](../../src) [web](https://example.org/a)',
  'docker/all-in-one/README.md':
    '# All in one\n\n## Ports\n\n[gallery](../../documentation/screenshots/README.md) ' +
    '[retake](../../documentation/screenshots/README.md#retake)',
  '.github/SECURITY.md': '# Security policy',
  'documentation/screenshots/README.md': '',
  'documentation/screenshots/desktop-map.webp': '',
  'src/Map.cs': '',
  'site/install.html': '<a href="docs/map.html#layers">Map</a> <a href="docs/">Docs</a>',
}

function build(changes = {}, options = {}) {
  const files = { ...FILES, ...changes }
  const { pages, search } = buildGuides({
    template: TEMPLATE,
    read: (file) => files[file],
    kind: (file) => {
      if (file in files) return 'file'
      return Object.keys(files).some((name) => name.startsWith(`${file}/`)) ? 'folder' : null
    },
    imageSize: () => ({ width: 1280, height: 800 }),
    guideFiles: ['documentation/features/MAP.md'],
    sitePages: ['site/install.html'],
    ...options,
  })
  return { ...Object.fromEntries(pages.map(({ name, html }) => [name, html])), search }
}

describe('pageName', () => {
  it.each([
    [INDEX, 'index.html'],
    ['documentation/HOME_ASSISTANT.md', 'home-assistant.html'],
    ['documentation/features/MAP.md', 'map.html'],
    ['docker/all-in-one/README.md', 'all-in-one.html'],
  ])('gives %s the page %s', (file, name) => {
    expect(pageName(file)).toBe(name)
  })
})

describe('readIndex', () => {
  it('takes the sections and every guide in the first column', () => {
    expect(readIndex(FILES[INDEX])).toEqual([
      {
        title: 'Using it',
        guides: [
          { file: 'documentation/features/MAP.md', title: 'Map', description: 'Trips & layers' },
          {
            file: 'documentation/screenshots/README.md',
            title: 'Screenshots',
            description: 'Every page',
          },
        ],
      },
      {
        title: 'Working on it',
        guides: [
          {
            file: 'docker/all-in-one/README.md',
            title: 'One container',
            description: 'The rest, also on the site',
          },
          {
            file: '.github/SECURITY.md',
            title: 'Security',
            description: 'The rest, also on the site',
          },
        ],
      },
    ])
  })
})

describe('buildGuides', () => {
  it('makes a page of every guide in the index, and none of the screenshots', () => {
    const { search, ...pages } = build()
    expect(Object.keys(pages)).toEqual([
      'index.html',
      'map.html',
      'all-in-one.html',
      'security.html',
    ])
    expect(search).not.toHaveLength(0)
  })

  it('fills in the template and leads its own links out of the folder', () => {
    const html = build()['map.html']
    expect(html).toContain('<title>The map</title><meta content="Trips &amp; layers" />')
    expect(html).toContain('<link href="https://joszz.github.io/GarageStack/docs/map.html" />')
    expect(html).toContain('<link href="../assets/docs.css" /><a href="../">Home</a>')
    expect(html).toContain('<a href="../docs/">Docs</a><a href="#main">Skip</a>')
    expect(html).toContain('/blob/main/documentation/features/MAP.md">Source</a>')
    expect(html).not.toContain('{{')
  })

  it('marks the page in the menu and lists its headings', () => {
    const html = build()['map.html']
    expect(html).toContain('<li><a href="map.html" aria-current="page">Map</a></li>')
    expect(html).toContain('<li><a href="../screenshots.html">Screenshots</a></li>')
    expect(html).toContain('<li><a href="all-in-one.html">One container</a></li>')
    expect(html).toContain('<li><a href="#layers">Layers</a></li>')
    expect(html).toContain(
      '<li class="docs-nav-sub"><a href="#fuel--more">Fuel &amp; more</a></li>',
    )
  })

  it('keeps links between guides on the site and sends the others to GitHub', () => {
    const pages = build()
    const github = 'https://github.com/joszz/GarageStack'
    expect(pages['map.html']).toContain('<a href="#layers">up</a>')
    expect(pages['map.html']).toContain('<a href="all-in-one.html#ports">container</a>')
    expect(pages['map.html']).toContain('<a href="index.html">index</a>')
    expect(pages['map.html']).toContain(`<a href="${github}/blob/main/src/Map.cs">code</a>`)
    expect(pages['map.html']).toContain(`<a href="${github}/tree/main/src">folder</a>`)
    expect(pages['map.html']).toContain('<a href="https://example.org/a">web</a>')
    expect(pages['map.html']).toContain('src="../screenshots/desktop-map.webp"')
    expect(pages['all-in-one.html']).toContain('<a href="../screenshots.html">gallery</a>')
    expect(pages['all-in-one.html']).toContain(
      `<a href="${github}/blob/main/documentation/screenshots/README.md#retake">retake</a>`,
    )
  })

  it('lists every heading with the text under it for the search, but not the index', () => {
    const { search } = build({
      '.github/SECURITY.md': '# Security policy\n\nReport *it*.\n\n## By mail\n\nTo us.',
    })
    expect(search.map(({ href }) => href)).toEqual([
      'map.html',
      'map.html#layers',
      'map.html#fuel--more',
      'all-in-one.html',
      'all-in-one.html#ports',
      'security.html',
      'security.html#by-mail',
    ])
    expect(search.slice(-2)).toEqual([
      {
        href: 'security.html',
        guide: 'Security policy',
        title: 'Security policy',
        text: 'Report it.',
      },
      {
        href: 'security.html#by-mail',
        guide: 'Security policy',
        title: 'By mail',
        text: 'To us.',
      },
    ])
  })

  it('names a guide by its title where the link shows its file name', () => {
    const html = build({
      '.github/SECURITY.md':
        '# Security\n\n[`MAP.md`](../documentation/features/MAP.md#layers) [MAP.md](../src/Map.cs) ' +
        '[the map, `MAP.md`](../documentation/features/MAP.md)',
    })['security.html']
    expect(html).toContain('<a href="map.html#layers">Map</a>')
    expect(html).toContain('src/Map.cs">MAP.md</a>')
    expect(html).toContain('<a href="map.html">the map, <code>MAP.md</code></a>')
  })

  it.each([
    ['a missing file', 'See [x](GONE.md)', 'links to .github/GONE.md, which does not exist'],
    ['a missing heading', 'See [x](#gone)', 'links to #gone, which is no heading in security.html'],
    [
      'a heading missing in another guide',
      '[x](../documentation/features/MAP.md#gone)',
      'links to #gone, which is no heading in map.html',
    ],
    ['a missing picture', '![x](../documentation/screenshots/gone.webp)', 'which is not in'],
    ['a picture from elsewhere', '![x](https://example.org/x.webp)', 'which is not in'],
    ['a bare placeholder', 'Open <your-host>', '<your-host> is not allowed'],
  ])('refuses %s', (_, text, message) => {
    expect(() => build({ '.github/SECURITY.md': `# Security\n\n${text}` })).toThrow(message)
  })

  it('refuses a guide the index leaves out', () => {
    expect(() => build({}, { guideFiles: ['documentation/NEW.md'] })).toThrow(
      'does not list documentation/NEW.md',
    )
  })

  it('refuses two guides that would share a page', () => {
    const index = FILES[INDEX].replace(
      '| Every page |',
      '| Every page |\n| [Map](MAP.md) | Again |',
    )
    expect(() => build({ [INDEX]: index, 'documentation/MAP.md': '# Again' })).toThrow(
      'shares its page',
    )
  })

  it.each([
    ['docs/gone.html', 'links to docs/gone.html, which does not exist'],
    ['docs/map.html#gone', 'links to #gone, which is no heading in map.html'],
  ])("refuses another page's link to %s", (href, message) => {
    expect(() => build({ 'site/install.html': `<a href="${href}">x</a>` })).toThrow(message)
  })
})
