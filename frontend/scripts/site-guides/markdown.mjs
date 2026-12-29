// Turns a guide's Markdown into the website's HTML, the way GitHub shows it: the same heading
// anchors, the same note boxes. Where a link or a picture leads is up to the caller (guides.mjs).
import MarkdownIt from 'markdown-it'

const { escapeHtml } = new MarkdownIt().utils

/** The label above a code block, by the language after its fence. Another language names itself. */
const CODE_LABELS = {
  bash: 'Shell',
  sh: 'Shell',
  powershell: 'PowerShell',
  yaml: 'YAML',
  json: 'JSON',
  sql: 'SQL',
  caddy: 'Caddyfile',
  text: '',
}

/** GitHub's note boxes (`> [!NOTE]`): the site's callout, in blue for the ones that only inform. */
const ALERTS = {
  NOTE: { title: 'Note', icon: 'book', className: 'callout callout-info' },
  TIP: { title: 'Tip', icon: 'book', className: 'callout callout-info' },
  IMPORTANT: { title: 'Important', icon: 'triangle-exclamation', className: 'callout' },
  WARNING: { title: 'Warning', icon: 'triangle-exclamation', className: 'callout' },
  CAUTION: { title: 'Caution', icon: 'triangle-exclamation', className: 'callout' },
}

/** HTML a guide may hold, without attributes. Anything else is most likely a placeholder such as
 *  <your-host> outside a code span, which a browser would silently leave out. */
const ALLOWED_TAGS = new Set(['details', 'summary', 'br', 'kbd', 'sub', 'sup'])

/** The anchor GitHub gives a heading, before the number it adds to a repeated one. */
export function headingAnchor(text) {
  return text
    .trim()
    .toLowerCase()
    .replace(/[^\p{L}\p{M}\p{N}\p{Pc}\- ]/gu, '')
    .replaceAll(' ', '-')
}

/** The plain text of an inline token, without its markup. */
export function plainText(inline) {
  return (inline.children ?? [])
    .map((token) => {
      if (token.type === 'text' || token.type === 'code_inline') return token.content
      return token.type === 'softbreak' ? ' ' : ''
    })
    .join('')
}

function checkHtml(html) {
  // An unclosed comment would hide the rest of the page, and no guide needs one.
  if (html.includes('<!--')) throw new Error('an HTML comment is not allowed')
  for (const [tag, name, rest] of html.matchAll(/<\/?([a-z][\w-]*)([^>]*)>/gi)) {
    if (!ALLOWED_TAGS.has(name.toLowerCase()) || /[^\s/]/.test(rest)) {
      throw new Error(`the HTML ${tag} is not allowed: put a placeholder between backticks`)
    }
  }
  return html
}

/** Marks each blockquote that starts with `[!NOTE]` or another alert, and takes that line out. */
function alerts({ tokens }) {
  for (let index = 0; index < tokens.length; index++) {
    if (tokens[index].type !== 'blockquote_open') continue
    const inline = tokens[index + 2]
    const marker = inline?.type === 'inline' && /^\[!([A-Z]+)\][ \t]*(?:\n|$)/.exec(inline.content)
    const alert = marker && ALERTS[marker[1]]
    if (!alert) continue
    const close = tokens.findIndex(
      (token, at) =>
        at > index && token.type === 'blockquote_close' && token.level === tokens[index].level,
    )
    tokens[index].meta = { alert }
    tokens[close].meta = { alert }
    inline.content = inline.content.slice(marker[0].length)
    // The marker had a paragraph to itself.
    if (inline.content === '') tokens.splice(index + 1, 3)
  }
}

/** Shows a guide's title where a link shows its file name, which only means something on GitHub. */
function linkTitles({ tokens, env }) {
  for (const { children } of tokens) {
    children?.forEach((token, index) => {
      if (token.type !== 'link_open' || children[index + 2]?.type !== 'link_close') return
      const text = children[index + 1]
      const title = /^[\w./-]+\.md$/.test(text.content) && env.title?.(token.attrGet('href'))
      if (!title) return
      text.type = 'text'
      text.tag = ''
      text.content = title
    })
  }
}

/** Gives every heading its anchor, and lists the headings in env. */
function headings({ tokens, env }) {
  const used = new Set()
  env.headings = []
  tokens.forEach((token, index) => {
    if (token.type !== 'heading_open') return
    const text = plainText(tokens[index + 1])
    const anchor = headingAnchor(text)
    let id = anchor
    for (let count = 1; used.has(id); count++) id = `${anchor}-${count}`
    used.add(id)
    token.attrSet('id', id)
    env.headings.push({ level: Number(token.tag.slice(1)), id, text })
  })
}

/** Lists the text under each heading in env, for the search: its paragraphs, tables and code. */
function searchText({ tokens, env }) {
  env.texts = env.headings.map(() => [])
  let current = -1
  tokens.forEach((token, index) => {
    if (token.type === 'heading_open') current++
    const under = env.texts[current]
    if (!under) return
    if (token.type === 'inline' && tokens[index - 1].type !== 'heading_open') {
      under.push(plainText(token))
    } else if (token.type === 'fence' || token.type === 'code_block') {
      under.push(token.content)
    } else if (token.type === 'html_block') {
      for (const [, summary] of token.content.matchAll(/<summary>([^<]*)<\/summary>/g)) {
        under.push(summary)
      }
    }
  })
}

/** A column's alignment as a class: the Content Security Policy blocks the style attribute. */
function alignment({ tokens }) {
  for (const token of tokens) {
    const style = token.attrGet('style')
    if (!style) continue
    token.attrs = token.attrs.filter(([name]) => name !== 'style')
    token.attrJoin('class', style.replace('text-align:', 'align-'))
  }
}

function codeBlock(code, language) {
  const label = CODE_LABELS[language] ?? language
  return `<div class="code-block" data-label="${escapeHtml(label)}"><pre><code>${escapeHtml(code)}</code></pre></div>\n`
}

const markdown = new MarkdownIt({ html: true })
markdown.core.ruler.before('inline', 'alerts', alerts)
markdown.core.ruler.push('link_titles', linkTitles)
markdown.core.ruler.push('headings', headings)
markdown.core.ruler.push('search_text', searchText)
markdown.core.ruler.push('alignment', alignment)

const { rules } = markdown.renderer
const plain = (tokens, index, options, env, self) => self.renderToken(tokens, index, options)

rules.html_block = (tokens, index) => checkHtml(tokens[index].content)
rules.html_inline = rules.html_block
rules.fence = (tokens, index) =>
  codeBlock(tokens[index].content, tokens[index].info.trim().split(/\s+/)[0])
rules.code_block = (tokens, index) => codeBlock(tokens[index].content, '')
// A wide table scrolls in its own box, so the page never does.
rules.table_open = () => '<div class="table-scroll"><table>\n'
rules.table_close = () => '</table></div>\n'

rules.blockquote_open = (tokens, index, ...rest) => {
  const alert = tokens[index].meta?.alert
  if (!alert) return plain(tokens, index, ...rest)
  return (
    `<div class="${alert.className}" role="note">` +
    `<svg class="icon" aria-hidden="true"><use href="../assets/icons.svg#${alert.icon}" /></svg>` +
    `<div><p class="callout-title">${alert.title}</p>\n`
  )
}
rules.blockquote_close = (tokens, index, ...rest) =>
  tokens[index].meta?.alert ? '</div></div>\n' : plain(tokens, index, ...rest)

rules.link_open = (tokens, index, options, env, self) => {
  const token = tokens[index]
  token.attrSet('href', env.link(token.attrGet('href')))
  return self.renderToken(tokens, index, options)
}
// A picture links to itself, which the screenshot viewer (site/assets/lightbox.js) opens.
rules.image = (tokens, index, options, env) => {
  const { src, width, height } = env.image(tokens[index].attrGet('src'))
  const alt = escapeHtml(plainText(tokens[index]))
  return (
    `<a href="${escapeHtml(src)}"><img class="shot" src="${escapeHtml(src)}" alt="${alt}" ` +
    `width="${width}" height="${height}" loading="lazy" /></a>`
  )
}

/** The tokens of a Markdown text, for reading what is in it. */
export function parseMarkdown(source) {
  return markdown.parse(source, {})
}

/**
 * A guide as HTML, with the headings in it and the plain text under each.
 *
 * @param {string} source The guide's Markdown.
 * @param {object} where
 * @param {(href: string) => string} where.link Where a link in the guide leads on the website.
 * @param {(href: string) => string | undefined} where.title The title of the guide it leads to.
 * @param {(src: string) => { src: string, width: number, height: number }} where.image The same
 *   for a picture.
 * @returns {{
 *   html: string,
 *   headings: { level: number, id: string, text: string }[],
 *   texts: string[],
 * }}
 */
export function renderMarkdown(source, { link, title, image }) {
  const env = { link, title, image }
  const html = markdown.render(source, env)
  const texts = env.texts.map((pieces) => pieces.join(' ').replace(/\s+/g, ' ').trim())
  return { html, headings: env.headings, texts }
}
