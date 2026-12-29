// The website's docs pages, from the guides in the repository. documentation/README.md, the index
// of the guides, decides which there are: every Markdown file in its tables becomes a page, and
// its headings and rows are the side menu. So a guide is written once, and reads both on GitHub
// and on the website.
import { posix } from 'node:path'
import MarkdownIt from 'markdown-it'
import { parseMarkdown, plainText, renderMarkdown } from './markdown.mjs'

const { escapeHtml } = new MarkdownIt().utils

export const INDEX = 'documentation/README.md'
const GITHUB = 'https://github.com/joszz/GarageStack'
const SITE = 'https://joszz.github.io/GarageStack/'
const SCREENSHOTS = 'documentation/screenshots/'

/** Files the website has a page of its own for, so they get none here. */
const OWN_PAGES = { [`${SCREENSHOTS}README.md`]: '../screenshots.html' }

const hasScheme = (href) => /^[a-z][a-z\d+.-]*:/i.test(href)

/** A guide's page: HOME_ASSISTANT.md is home-assistant.html, all-in-one/README.md its folder. */
export function pageName(file) {
  if (file === INDEX) return 'index.html'
  const name = posix.basename(file, '.md')
  const own = name === 'README' ? posix.basename(posix.dirname(file)) : name
  return `${own.toLowerCase().replaceAll('_', '-')}.html`
}

/** The file a relative link in `from` points at, with the anchor behind it. */
function target(from, href) {
  const [path, anchor = ''] = decodeURI(href).split('#')
  return { file: path ? posix.join(posix.dirname(from), path) : from, anchor }
}

/**
 * The index's sections, each with the guides its table links to in the first column.
 *
 * @param {string} source documentation/README.md
 * @returns {{ title: string, guides: { file: string, title: string, description: string }[] }[]}
 */
export function readIndex(source) {
  const sections = []
  const tokens = parseMarkdown(source)
  tokens.forEach((token, index) => {
    if (token.type === 'heading_open' && token.tag === 'h2') {
      sections.push({ title: plainText(tokens[index + 1]), guides: [] })
    }
    // A row's first two cells: tr_open, td_open, inline, td_close, td_open, inline.
    if (token.type !== 'tr_open' || tokens[index + 1].type !== 'td_open') return
    const links = tokens[index + 2].children
    const description = plainText(tokens[index + 5])
    links.forEach((link, at) => {
      if (link.type !== 'link_open' || hasScheme(link.attrGet('href'))) return
      const text = links[at + 1].content
      sections.at(-1).guides.push({
        file: target(INDEX, link.attrGet('href')).file,
        title: text.charAt(0).toUpperCase() + text.slice(1),
        description,
      })
    })
  })
  return sections.filter((section) => section.guides.length > 0)
}

function menu(sections, current, pageOf) {
  const item = ({ file, title }) =>
    `<li><a href="${pageOf(file)}"${file === current ? ' aria-current="page"' : ''}>${escapeHtml(title)}</a></li>`
  return sections
    .map(
      ({ title, guides }) =>
        `<p class="docs-nav-title">${escapeHtml(title)}</p>\n<ul>\n${guides.map(item).join('\n')}\n</ul>`,
    )
    .join('\n')
}

function contents(headings) {
  const items = headings
    .filter(({ level }) => level === 2 || level === 3)
    .map(
      ({ level, id, text }) =>
        `<li${level === 3 ? ' class="docs-nav-sub"' : ''}><a href="#${escapeHtml(id)}">${escapeHtml(text)}</a></li>`,
    )
  return `<ul>\n${items.join('\n')}\n</ul>`
}

/** What the search finds of a guide: each heading with the text under it (site/assets/search.js). */
function searchable(page, headings, texts) {
  return headings.map(({ level, id, text: title }, index) => ({
    href: level === 1 ? page : `${page}#${id}`,
    guide: headings[0].text,
    title,
    text: texts[index],
  }))
}

/** The template with its {{slots}} filled in, and its own links leading out of docs/. */
function fill(template, slots) {
  return template
    .replace(/\b(href|src)="(?![a-z]+:|#|\/|\{\{)(?:\.\/)?/g, '$1="../')
    .replace(/\{\{(\w+)\}\}/g, (slot, name) => {
      if (!(name in slots)) throw new Error(`the template has an unknown slot ${slot}`)
      return slots[name]
    })
}

/**
 * Every docs page, and what the search finds in them. Throws with the whole list when a guide links to a file or a heading that is
 * not there, so a broken link never reaches the website.
 *
 * @param {object} options
 * @param {string} options.template The page around a guide (site/templates/guide.html).
 * @param {(file: string) => string} options.read A file of the repository, by its path in it.
 * @param {(file: string) => 'file' | 'folder' | null} options.kind What is at a path.
 * @param {(file: string) => { width: number, height: number }} options.imageSize
 * @param {string[]} options.guideFiles The Markdown files that have to be in the index.
 * @param {string[]} options.sitePages The website's other pages, whose links to a guide are checked.
 * @returns {{
 *   pages: { name: string, html: string }[],
 *   search: { href: string, guide: string, title: string, text: string }[],
 * }}
 */
export function buildGuides({ template, read, kind, imageSize, guideFiles, sitePages }) {
  const problems = []
  const index = read(INDEX)
  const sections = readIndex(index)
  const guides = [
    {
      file: INDEX,
      description: 'The guides to installing, using and connecting GarageStack.',
    },
    ...sections.flatMap((section) => section.guides).filter(({ file }) => !(file in OWN_PAGES)),
  ]
  const titles = new Map(
    sections.flatMap((section) => section.guides).map(({ file, title }) => [file, title]),
  )
  const pages = new Map()
  for (const { file } of guides) {
    if ([...pages.values()].includes(pageName(file))) {
      problems.push(`${INDEX}: ${file} is listed twice, or shares its page with another guide`)
    }
    pages.set(file, pageName(file))
  }
  for (const file of guideFiles) {
    if (!pages.has(file) && !(file in OWN_PAGES)) problems.push(`${INDEX} does not list ${file}`)
  }

  // Checked once every guide is rendered, since a link can lead to a heading in a later one.
  const anchorLinks = []
  function link(from, href) {
    if (hasScheme(href)) return href
    const { file, anchor } = target(from, href)
    const hash = anchor && `#${anchor}`
    if (pages.has(file)) {
      if (anchor) anchorLinks.push({ from, page: pages.get(file), anchor })
      return file === from && anchor ? hash : pages.get(file) + hash
    }
    // The website's page has headings of its own, so a link to a part of the file goes to GitHub.
    if (file in OWN_PAGES && !anchor) return OWN_PAGES[file]
    const found = kind(file)
    if (!found) problems.push(`${from} links to ${file}, which does not exist`)
    return `${GITHUB}/${found === 'folder' ? 'tree' : 'blob'}/main/${file}${hash}`
  }
  function image(from, src) {
    const { file } = target(from, src)
    if (hasScheme(src) || !file.startsWith(SCREENSHOTS) || kind(file) !== 'file') {
      problems.push(`${from} shows ${src}, which is not in ${SCREENSHOTS}`)
      return { src, width: 0, height: 0 }
    }
    return { src: `../screenshots/${posix.basename(file)}`, ...imageSize(file) }
  }

  const anchors = new Map()
  const built = []
  const search = []
  for (const { file, description } of guides) {
    const name = pages.get(file)
    try {
      const { html, headings, texts } = renderMarkdown(file === INDEX ? index : read(file), {
        link: (href) => link(file, href),
        title: (href) => (hasScheme(href) ? undefined : titles.get(target(file, href).file)),
        image: (src) => image(file, src),
      })
      anchors.set(name, new Set(headings.map(({ id }) => id)))
      // The index only names the guides, which the search finds themselves.
      if (file !== INDEX) search.push(...searchable(name, headings, texts))
      built.push({
        name,
        html: fill(template, {
          title: escapeHtml(headings[0].text),
          description: escapeHtml(description),
          url: SITE + (file === INDEX ? 'docs/' : `docs/${name}`),
          source: `${GITHUB}/blob/main/${file}`,
          menu: menu(sections, file, (guide) =>
            link(INDEX, posix.relative('documentation', guide)),
          ),
          contents: contents(headings),
          body: html,
        }),
      })
    } catch (error) {
      problems.push(`${file}: ${error.message}`)
    }
  }

  for (const page of sitePages) {
    for (const [, name, anchor] of read(page).matchAll(/href="docs\/([^"#]*)(?:#([^"]*))?"/g)) {
      const linked = name || 'index.html'
      if (!anchors.has(linked)) problems.push(`${page} links to docs/${name}, which does not exist`)
      else if (anchor) anchorLinks.push({ from: page, page: linked, anchor })
    }
  }
  for (const { from, page, anchor } of anchorLinks) {
    if (!anchors.get(page)?.has(anchor)) {
      problems.push(`${from} links to #${anchor}, which is no heading in ${page}`)
    }
  }

  if (problems.length > 0) throw new Error([...new Set(problems)].join('\n  '))
  return { pages: built, search }
}
