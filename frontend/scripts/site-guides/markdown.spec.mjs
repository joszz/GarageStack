import { describe, it, expect } from 'vitest'
import { headingAnchor, renderMarkdown } from './markdown.mjs'

const render = (source) =>
  renderMarkdown(source, {
    link: (href) => `linked:${href}`,
    image: (src) => ({ src: `shown/${src}`, width: 1280, height: 800 }),
  })

describe('headingAnchor', () => {
  it.each([
    ['Updating, monitoring and backups', 'updating-monitoring-and-backups'],
    ['2. Create your .env file', '2-create-your-env-file'],
    ["GarageStack's own sensors", 'garagestacks-own-sensors'],
    ['/api/auth/oidc/login returns 404', 'apiauthoidclogin-returns-404'],
    ['Invalid / missing HA_MQTT_PASSWORD', 'invalid--missing-ha_mqtt_password'],
    ['Één auto', 'één-auto'],
  ])('gives "%s" the anchor GitHub does', (text, anchor) => {
    expect(headingAnchor(text)).toBe(anchor)
  })
})

describe('renderMarkdown', () => {
  it('lists the headings by their plain text and numbers a repeated anchor', () => {
    const { html, headings } = render(
      '# The `.env` file\n\n## Setup\n\n## Setup\n\n### [Map](MAP.md)',
    )
    expect(headings).toEqual([
      { level: 1, id: 'the-env-file', text: 'The .env file' },
      { level: 2, id: 'setup', text: 'Setup' },
      { level: 2, id: 'setup-1', text: 'Setup' },
      { level: 3, id: 'map', text: 'Map' },
    ])
    expect(html).toContain('<h2 id="setup-1">Setup</h2>')
  })

  it('gives the plain text under each heading, tables, code and folded parts included', () => {
    const { texts } = render(
      'Before\n\n# One\n\n- a **bold**\n  word\n\n| Name | Is |\n| --- | --- |\n| `KEY` | [x](y) |\n\n' +
        '## Two\n\n```bash\nrun   it\n```\n\n<details>\n<summary>More</summary>\n\nhidden\n\n</details>\n\n## Three',
    )
    expect(texts).toEqual(['a bold word Name Is KEY x', 'run it More hidden', ''])
  })

  it('sends links and pictures where the caller says', () => {
    const { html } = render('See [the map](MAP.md#layers).\n\n![A "map" & more](map.webp)')
    expect(html).toContain('<a href="linked:MAP.md#layers">the map</a>')
    expect(html).toContain(
      '<a href="shown/map.webp"><img class="shot" src="shown/map.webp" alt="A &quot;map&quot; &amp; more" width="1280" height="800" loading="lazy" /></a>',
    )
  })

  it('labels a code block by its language and escapes what is in it', () => {
    const { html } = render(
      '```bash\necho "<token>"\n```\n\n```toml\na = 1\n```\n\n```text\nplain\n```',
    )
    expect(html).toContain(
      '<div class="code-block" data-label="Shell"><pre><code>echo &quot;&lt;token&gt;&quot;\n</code></pre></div>',
    )
    expect(html).toContain('data-label="toml"')
    expect(html).toContain('data-label=""')
  })

  it.each(['> [!NOTE]\n> Read **this**.', '> [!NOTE]\n>\n> Read **this**.'])(
    'turns a GitHub note into a callout',
    (source) => {
      const { html } = render(source)
      expect(html).toContain('<div class="callout callout-info" role="note">')
      expect(html).toContain(
        '<p class="callout-title">Note</p>\n<p>Read <strong>this</strong>.</p>',
      )
      expect(html).not.toContain('[!NOTE]')
      expect(html).not.toContain('blockquote')
    },
  )

  it('keeps an ordinary quote inside a callout and beside it', () => {
    const { html } = render('> [!WARNING]\n> Careful\n>\n> > quoted\n\n> plain')
    expect(html.match(/<blockquote>/g)).toHaveLength(2)
    expect(html.match(/<\/blockquote>/g)).toHaveLength(2)
    expect(html.match(/class="callout"/g)).toHaveLength(1)
  })

  it('aligns a column with a class, never a style attribute', () => {
    const { html } = render('| a | b |\n| --- | ---: |\n| 1 | 2 |')
    expect(html).toContain('<div class="table-scroll"><table>')
    expect(html).toContain('<td class="align-right">2</td>')
    expect(html).not.toContain('style=')
  })

  it('keeps a folded part and the Markdown in it', () => {
    const { html } = render('<details>\n<summary>More</summary>\n\n- *one*\n\n</details>')
    expect(html).toContain('<summary>More</summary>')
    expect(html).toContain('<li><em>one</em></li>')
  })

  it.each([
    'Open http://<your-host>/ now',
    '<img src="x.webp">',
    '<details class="x">\n\n</details>',
    '<!-- a comment -->',
    '<!-- never closed\n\n## Hidden',
  ])('refuses other HTML: %s', (source) => {
    expect(() => render(source)).toThrow('is not allowed')
  })
})
